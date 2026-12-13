"""Read the static glTF collection, generate derivative assets and export measured results."""
import argparse
from array import array
from collections import Counter, defaultdict
import copy
import csv
import hashlib
import io
import json
import math
import os
from pathlib import Path
import re
import struct
import subprocess
import tempfile
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[4]
ASSETS = ROOT / 'Assets'
OUTPUT = ASSETS / 'Optimized'
VERSION = 1
PILOT = 'M-04'
BUDGETS = dict(zip(
    ('M-01', 'M-02', 'M-03', 'M-04', 'M-05', 'M-06', 'M-07', 'M-08', 'M-09',
     'M-10', 'M-11', 'M-12', 'M-13', 'M-14', 'M-15', 'M-16', 'M-17',
     'V-01', 'V-06', 'V-07', 'V-08', 'VehicleOverview'),
    (120000, 60000, 55000, 30000, 40000, 25000, 20000, 25000, 20000, 50000,
     45000, 30000, 35000, 14000, 14000, 45000, 60000, 60000, 16000, 45000, 50000, 125000)))
COMPONENTS = {5120: 'b', 5121: 'B', 5122: 'h', 5123: 'H', 5125: 'I', 5126: 'f'}
WIDTHS = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}
IDENTITY = tuple(float(i % 5 == 0) for i in range(16))
WINDOWS_HIDDEN = getattr(subprocess, 'CREATE_NO_WINDOW', 0)


def relative(path):
    return path.relative_to(ROOT).as_posix()


def atomic(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    # Stage outside Assets, on the same volume, to keep Unity's importer away from partial writes.
    with tempfile.NamedTemporaryFile(dir=ROOT, prefix='.bugatti-optimization-', delete=False) as handle:
        staged = Path(handle.name)
        handle.write(data)
    try:
        os.replace(staged, path)
    finally:
        staged.unlink(missing_ok=True)


def write_json(path, data):
    atomic(path, (json.dumps(data, ensure_ascii=False, indent=2) + '\n').encode('utf-8'))


def digest(data):
    return hashlib.sha256(data).hexdigest()


def model_sources():
    for directory in sorted((ASSETS / 'Pieces').iterdir()):
        if not directory.is_dir():
            continue
        files = [p for p in directory.iterdir() if p.suffix.lower() in ('.glb', '.gltf')]
        if len(files) != 1:
            raise ValueError(f'{directory.name}: expected one glTF model, found {len(files)}.')
        yield directory.name.split('_', 1)[0], files[0]


def dependency(source, uri):
    path = (source.parent / unquote(uri)).resolve()
    if not path.is_relative_to((ASSETS / 'Pieces').resolve()) and not path.is_relative_to(OUTPUT.resolve()):
        raise ValueError(f'Unsupported external URI: {uri}')
    return path


class Gltf:
    def __init__(self, path):
        self.path = path
        self.size = path.stat().st_size
        self.files = {}
        raw = path.read_bytes()
        self.file_hash = digest(raw)
        packed = None
        if path.suffix.lower() == '.glb':
            magic, version, size, json_size, kind = struct.unpack_from('<4sIIII', raw)
            if (magic, version, size, kind) != (b'glTF', 2, len(raw), 0x4E4F534A):
                raise ValueError(f'Invalid GLB header: {path}')
            end = 20 + json_size
            self.doc = json.loads(raw[20:end])
            if end < len(raw):
                size, kind = struct.unpack_from('<II', raw, end)
                if kind != 0x004E4942 or end + 8 + size != len(raw):
                    raise ValueError(f'Unexpected GLB chunk: {path}')
                packed = memoryview(raw)[end + 8:]
        else:
            self.doc = json.loads(raw.decode('utf-8-sig'))
        self.buffers = [self.external(buffer['uri']) if 'uri' in buffer else packed
                        for buffer in self.doc.get('buffers', [])]
        for data, item in zip(self.buffers, self.doc.get('buffers', [])):
            if data is None or len(data) < item['byteLength']:
                raise ValueError(f'Missing or truncated buffer in {path}')

    def external(self, uri):
        path = dependency(self.path, uri)
        if path not in self.files:
            self.files[path] = path.read_bytes()
        return self.files[path]

    def image(self, item):
        if 'uri' in item:
            return self.external(item['uri'])
        return self.view(item['bufferView'])

    def view(self, view_index):
        view = self.doc['bufferViews'][view_index]
        start = view.get('byteOffset', 0)
        return memoryview(self.buffers[view['buffer']])[start:start + view['byteLength']]

    def accessor(self, index):
        item = self.doc['accessors'][index]
        if 'sparse' in item or 'bufferView' not in item:
            raise ValueError('Sparse and implicit accessors require a separate reducer.')
        width = WIDTHS[item['type']]
        parser = struct.Struct('<' + COMPONENTS[item['componentType']] * width)
        offset = item.get('byteOffset', 0)
        step = self.doc['bufferViews'][item['bufferView']].get('byteStride', parser.size)
        data = self.view(item['bufferView'])
        count = item['count']
        if count and offset + (count - 1) * step + parser.size > len(data):
            raise ValueError('Accessor exceeds its buffer view.')
        if step == parser.size:
            return parser, data[offset:offset + count * step]
        return parser, b''.join(data[p:p + parser.size] for p in range(offset, offset + count * step, step))

    def hash(self):
        for item in self.doc.get('images', []):
            self.image(item)
        payload = [self.file_hash, *[digest(data) for _, data in sorted(self.files.items())]]
        return digest(''.join(payload).encode())

    def total_bytes(self):
        return self.size + sum(map(len, self.files.values()))


def image_details(data):
    if data[:8] == b'\x89PNG\r\n\x1a\n':
        return 'png', *struct.unpack_from('>II', data, 16)
    if data[:2] == b'\xff\xd8':
        i = 2
        while i + 8 < len(data):
            if data[i] != 255:
                break
            marker = data[i + 1]
            if marker == 255:
                i += 1
                continue
            length = struct.unpack_from('>H', data, i + 2)[0]
            if marker in {192, 193, 194, 195, 197, 198, 199, 201, 202, 203, 205, 206, 207}:
                height, width = struct.unpack_from('>HH', data, i + 5)
                return 'jpg', width, height
            if length < 2:
                break
            i += 2 + length
    raise ValueError('Unsupported or invalid image encoding. Expected PNG/JPEG.')


def image_usage(doc):
    roles = defaultdict(set)
    samplers = defaultdict(set)

    def visit(obj):
        for key, value in obj.items():
            if isinstance(value, dict):
                if key.lower().endswith('texture') and isinstance(value.get('index'), int):
                    texture = doc['textures'][value['index']]
                    image = texture['source']
                    roles[image].add(key)
                    sampler_index = texture.get('sampler')
                    sampler = doc['samplers'][sampler_index] if sampler_index is not None else {}
                    samplers[image].add((sampler.get('wrapS', 10497), sampler.get('wrapT', 10497),
                                         sampler.get('magFilter', 9729), sampler.get('minFilter', 9987)))
                else:
                    visit(value)

    for material in doc.get('materials', []):
        visit(material)
    return roles, samplers


def node_matrix(node):
    if 'matrix' in node:
        return tuple(node['matrix'])
    x, y, z, w = node.get('rotation', (0., 0., 0., 1.))
    sx, sy, sz = node.get('scale', (1., 1., 1.))
    tx, ty, tz = node.get('translation', (0., 0., 0.))
    return ((1-2*(y*y+z*z))*sx, 2*(x*y+z*w)*sx, 2*(x*z-y*w)*sx, 0.,
            2*(x*y-z*w)*sy, (1-2*(x*x+z*z))*sy, 2*(y*z+x*w)*sy, 0.,
            2*(x*z+y*w)*sz, 2*(y*z-x*w)*sz, (1-2*(x*x+y*y))*sz, 0.,
            tx, ty, tz, 1.)


def multiply(a, b):
    return tuple(sum(a[row + 4*k] * b[k + 4*col] for k in range(4))
                 for col in range(4) for row in range(4))


def dimensions(doc):
    points = []
    references = Counter()

    def visit(index, parent):
        node = doc['nodes'][index]
        world = multiply(parent, node_matrix(node))
        if 'mesh' in node:
            mesh = node['mesh']
            references[mesh] += 1
            for primitive in doc['meshes'][mesh]['primitives']:
                accessor = doc['accessors'][primitive['attributes']['POSITION']]
                lo, hi = accessor['min'], accessor['max']
                for x in (lo[0], hi[0]):
                    for y in (lo[1], hi[1]):
                        for z in (lo[2], hi[2]):
                            points.append(tuple(world[i]*x + world[i+4]*y + world[i+8]*z + world[i+12]
                                                for i in range(3)))
        for child in node.get('children', []):
            visit(child, world)

    for root in doc['scenes'][doc.get('scene', 0)]['nodes']:
        visit(root, IDENTITY)
    if not points:
        raise ValueError('Default scene contains no mesh bounds.')
    return [round(max(axis) - min(axis), 7) for axis in zip(*points)], references


def triangle_count(doc, primitive):
    if primitive.get('mode', 4) != 4:
        raise ValueError('Only triangle-list primitives are supported.')
    index = primitive.get('indices', primitive['attributes']['POSITION'])
    count = doc['accessors'][index]['count']
    if count % 3:
        raise ValueError('Invalid triangle index count.')
    return count // 3


def source_metrics(model, identifier, include_duplicates):
    doc = model.doc
    meshes = doc['meshes']
    extent, refs = dimensions(doc)
    used_accessors = set()
    positions = set()
    triangles = instances = submeshes = index_bytes = 0
    fingerprints = Counter()
    for i, mesh in enumerate(meshes):
        fingerprint = hashlib.sha256()
        for primitive in mesh['primitives']:
            count = triangle_count(doc, primitive)
            triangles += count
            instances += count * refs[i]
            submeshes += 1
            positions.add(primitive['attributes']['POSITION'])
            used_accessors.update(primitive['attributes'].values())
            if 'indices' in primitive:
                size = struct.calcsize(COMPONENTS[doc['accessors'][primitive['indices']]['componentType']])
                index_bytes += count * 3 * size
            if include_duplicates:
                for semantic, index in sorted(primitive['attributes'].items()) + (
                        [('indices', primitive['indices'])] if 'indices' in primitive else []):
                    parser, raw = model.accessor(index)
                    fingerprint.update(f'{semantic}:{parser.format}:{len(raw)}'.encode())
                    fingerprint.update(raw)
        if include_duplicates:
            fingerprints[fingerprint.hexdigest()] += 1

    vertices = sum(doc['accessors'][i]['count'] for i in positions)
    vertex_bytes = sum(doc['accessors'][i]['count'] * WIDTHS[doc['accessors'][i]['type']] *
                       struct.calcsize(COMPONENTS[doc['accessors'][i]['componentType']]) for i in used_accessors)
    roles, _ = image_usage(doc)
    images = []
    for i, item in enumerate(doc.get('images', [])):
        raw = model.image(item)
        encoding, width, height = image_details(raw)
        images.append(dict(name=item.get('name') or item.get('uri') or f'image {i}',
                           encoding=encoding, width=width, height=height, bytes=len(raw),
                           roles=sorted(roles[i])))
    material_count = len(doc.get('materials', []))
    pbr_flags = sorted({key for mat in doc.get('materials', []) for key in mat.get('extensions', {})})
    alpha = sum(mat.get('alphaMode', 'OPAQUE') != 'OPAQUE' for mat in doc.get('materials', []))
    geometry_memory = vertex_bytes + index_bytes
    texture_memory = round(sum(image['width'] * image['height'] * 4 * 4 / 3 for image in images))
    return dict(format=model.path.suffix[1:].upper(), fileBytes=model.size, totalBytes=model.total_bytes(),
                meshes=len(meshes), vertices=vertices, triangles=triangles, sceneTriangles=instances,
                submeshes=submeshes, materials=material_count, textures=len(doc.get('textures', [])), images=images,
                dimensions=extent, animations=len(doc.get('animations', [])), skins=len(doc.get('skins', [])),
                meshInstances=sum(refs.values()), repeatedInstances=sum(max(0, n-1) for n in refs.values()),
                duplicateMeshes=sum(n-1 for n in fingerprints.values() if n > 1),
                geometryBytes=geometry_memory, rgbaMipBytes=texture_memory,
                materialExtensions=pbr_flags, alphaMaterials=alpha,
                complexity=('Critique' if triangles >= 1000000 else 'Élevée' if triangles >= 180000 else
                            'Moyenne' if triangles >= 50000 else 'Légère'),
                target=BUDGETS.get(identifier, 30000))





def toolkit_fingerprint():
    files = (Path(__file__), Path(__file__).with_name('MeshCluster.cs.txt'),
             Path(__file__).with_name('ResizeTexture.ps1'))
    return digest(b''.join(file.read_bytes() for file in files))


def native_tool():
    source = Path(__file__).with_name('MeshCluster.cs.txt')
    unity = os.environ.get('BUGATTI_UNITY_DATA')
    if not unity:
        version = (ROOT / 'ProjectSettings' / 'ProjectVersion.txt').read_text().splitlines()[0].split()[-1]
        unity = Path(os.environ.get('ProgramFiles', r'C:\Program Files')) / f'Unity/Hub/Editor/{version}/Editor/Data'
    unity = Path(unity)
    coreroot = unity / 'NetCoreRuntime'
    dotnet = coreroot / 'dotnet.exe'
    compiler = unity / 'DotNetSdkRoslyn' / 'csc.dll'
    if not dotnet.is_file() or not compiler.is_file():
        raise RuntimeError('Roslyn / .NET fourni par Unity introuvable. Vérifiez BUGATTI_UNITY_DATA.')
    framework = max((coreroot / 'shared' / 'Microsoft.NETCore.App').iterdir(), key=lambda f: f.name)
    cache_id = digest(source.read_bytes() + str(unity).encode() + framework.name.encode())[:16]
    cache = Path(tempfile.gettempdir()) / 'BugattiMeshTools' / cache_id
    dll = cache / 'MeshCluster.dll'
    config = cache / 'MeshCluster.runtimeconfig.json'
    if not dll.is_file() or not config.is_file():
        cache.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix='compile-', dir=cache) as folder:
            stage = Path(folder)
            input_file = stage / 'MeshCluster.cs'
            input_file.write_bytes(source.read_bytes())
            command = ['-nologo', '-nostdlib', '-optimize+', '-warnaserror', '-target:exe',
                       f'-out:"{stage / dll.name}"', f'"{input_file}"']
            references = ('System.Private.CoreLib.dll', 'System.Runtime.dll', 'System.Console.dll',
                          'System.Collections.dll', 'System.Numerics.Vectors.dll')
            command.extend(f'-reference:"{framework / name}"' for name in references)
            response = stage / 'compiler.rsp'
            response.write_text('\n'.join(command), encoding='utf-8')
            subprocess.run([str(dotnet), str(compiler), '@' + str(response)], creationflags=WINDOWS_HIDDEN, check=True)
            os.replace(stage / dll.name, dll)
        options = dict(runtimeOptions=dict(tfm='net6.0', framework=dict(
            name='Microsoft.NETCore.App', version=framework.name)))
        write_json(config, options)
    return [str(dotnet), str(dll)]

class GeometryWriter:
    def __init__(self):
        self.data = bytearray()
        self.views = []
        self.accessors = []

    def add(self, raw, sample, target, bounds=None):
        self.data.extend(b'\0' * (-len(self.data) % 4))
        self.views.append(dict(buffer=0, byteOffset=len(self.data), byteLength=len(raw), target=target))
        self.data.extend(raw)
        item = {key: sample[key] for key in ('componentType', 'type', 'count', 'normalized', 'name') if key in sample}
        item['bufferView'] = len(self.views) - 1
        if bounds is not None:
            item['min'], item['max'] = bounds
        self.accessors.append(item)
        return len(self.accessors) - 1

    def finish(self, doc):
        doc['buffers'] = [dict(byteLength=len(self.data))]
        doc['bufferViews'] = self.views
        doc['accessors'] = self.accessors
        raw = json.dumps(doc, ensure_ascii=False, separators=(',', ':'), allow_nan=False).encode('utf-8')
        raw += b' ' * (-len(raw) % 4)
        self.data.extend(b'\0' * (-len(self.data) % 4))
        header = struct.pack('<4sIIII', b'glTF', 2, 28 + len(raw) + len(self.data), len(raw), 0x4E4F534A)
        return header + raw + struct.pack('<II', len(self.data), 0x004E4942) + self.data


def validate_supported(doc):
    unsupported = set(doc.get('extensionsUsed', [])) - {'KHR_materials_specular'}
    if unsupported or doc.get('animations') or doc.get('skins') or any(
            primitive.get('targets') or primitive.get('extensions')
            for mesh in doc['meshes'] for primitive in mesh['primitives']):
        raise ValueError(f'Unsupported geometry/features for static optimization: {sorted(unsupported)}')


def resize_image(raw, encoding, cap):
    with tempfile.TemporaryDirectory(prefix='bugatti-texture-') as folder:
        source = Path(folder) / f'source.{encoding}'
        target = Path(folder) / 'resized.png'
        source.write_bytes(raw)
        script = Path(__file__).with_name('ResizeTexture.ps1')
        subprocess.run(['powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', str(script),
                        '-InputFile', str(source), '-OutputFile', str(target), '-MaxSize', str(cap)],
                       check=True, creationflags=WINDOWS_HIDDEN)
        return target.read_bytes()


def texture_variants(model, cap):
    roles, samplers = image_usage(model.doc)
    variants = []
    for index, image in enumerate(model.doc.get('images', [])):
        raw = model.image(image)
        encoding, width, height = image_details(raw)
        tags = roles[index]
        srgb = bool(tags & {'baseColorTexture', 'emissiveTexture', 'specularColorTexture'})
        if srgb and tags - {'baseColorTexture', 'emissiveTexture', 'specularColorTexture'}:
            raise ValueError('An image is shared between color and data uses. Split manually.')
        available = samplers[index]
        if len(available) > 1:
            raise ValueError('An image uses multiple sampler settings. Split manually.')
        wrap_u, wrap_v, mag, min_filter = next(iter(available), (10497, 10497, 9729, 9987))
        normal = 'normalTexture' in tags
        cap_for_map = min(cap, 1024) if not srgb and not normal else cap
        identity = repr((srgb, normal, cap_for_map, wrap_u, wrap_v, mag, min_filter)).encode()
        suffix = 'normal' if normal else 'srgb' if srgb else 'linear'
        shrink = max(width, height) > cap_for_map
        extension = 'png' if shrink else encoding
        file = OUTPUT / 'Textures' / f'{digest(b"resize-v1" + identity + raw)[:24]}-{suffix}.{extension}'
        if not file.is_file():
            data = resize_image(raw, encoding, cap_for_map) if shrink else raw
            atomic(file, data)
        data = file.read_bytes()
        _, out_width, out_height = image_details(data)
        if max(out_width, out_height) > cap_for_map:
            raise ValueError(f'Texture size remained above its cap: {file.name}')
        variants.append(dict(path=relative(file), width=out_width, height=out_height, maxSize=cap_for_map,
                             srgb=srgb, normal=normal, wrapU=wrap_u, wrapV=wrap_v, mag=mag,
                             minFilter=min_filter, bytes=len(data), sha256=digest(data), roles=sorted(tags)))
    return variants


def remap_from_native(exe, workspace, model, primitive, budget, attributes, count):
    floats, positions = attributes['POSITION']
    if floats.format != '<fff':
        raise ValueError('Expected FLOAT VEC3 positions.')
    normals = attributes.get('NORMAL')
    uv = attributes.get('TEXCOORD_0')
    if ((normals and normals[0].format != '<fff') or (uv and uv[0].format != '<ff') or
            any(key.startswith(('COLOR', 'JOINTS', 'WEIGHTS')) for key in attributes)):
        raise ValueError('Unrecognized attributes for clustering.')
    packed = bytearray(count * 32)
    current = struct.Struct('<8f')
    normal_parser, normal_data = normals or (None, None)
    uv_parser, uv_data = uv or (None, None)
    for i, position in enumerate(floats.iter_unpack(positions)):
        normal = normal_parser.unpack_from(normal_data, i * 12) if normals else (0., 0., 0.)
        texcoord = uv_parser.unpack_from(uv_data, i * 8) if uv else (0., 0.)
        current.pack_into(packed, i * 32, *position, *normal, *texcoord)
    faces = triangle_count(model.doc, primitive)
    source = workspace / 'input.bin'
    reduced = workspace / 'output.bin'
    with source.open('wb') as stream:
        stream.write(struct.pack('<II', count, faces))
        stream.write(packed)
        if 'indices' in primitive:
            parser, raw = model.accessor(primitive['indices'])
            if parser.format == '<I':
                stream.write(raw)
            else:
                array('I', (i[0] for i in parser.iter_unpack(raw))).tofile(stream)
        else:
            array('I', range(count)).tofile(stream)
    subprocess.run([*exe, str(source), str(reduced), str(budget)], check=True, creationflags=WINDOWS_HIDDEN)
    with reduced.open('rb') as stream:
        vertices, tris = struct.unpack('<II', stream.read(8))
        attrs, coords = array('I'), array('I')
        attrs.fromfile(stream, vertices)
        coords.fromfile(stream, vertices)
        return attrs, coords, tris, stream.read()


def position_bounds(parser, data):
    points = parser.iter_unpack(data)
    low = list(next(points))
    high = list(low)
    for point in points:
        for axis in range(3):
            low[axis] = min(low[axis], point[axis])
            high[axis] = max(high[axis], point[axis])
    return low, high


def emit_geometry(model, budgets, textures, exe, workspace):
    result = copy.deepcopy(model.doc)
    writer = GeometryWriter()
    source_accessors = model.doc['accessors']
    problems = []
    for mesh_index, mesh in enumerate(result['meshes']):
        for submesh_index, out in enumerate(mesh['primitives']):
            source = model.doc['meshes'][mesh_index]['primitives'][submesh_index]
            attributes = {name: model.accessor(index) for name, index in source['attributes'].items()}
            count = source_accessors[source['attributes']['POSITION']]['count']
            before = triangle_count(model.doc, source)
            target = budgets[mesh_index, submesh_index]
            if before > target:
                attrs, coords, tris, index_bytes = remap_from_native(exe, workspace, model, source, target, attributes, count)
                if tris > target * 1.2:
                    problems.append(f'Mesh {mesh_index}/{submesh_index}: budget {target} dépassé ({tris}).')
            else:
                attrs, coords, tris = None, None, before
                index_bytes = None

            for name, index in source['attributes'].items():
                parser, raw = attributes[name]
                head = dict(source_accessors[index])
                changed = coords if name == 'POSITION' else attrs
                if changed is not None:
                    size = parser.size
                    raw = b''.join(raw[i * size:(i + 1) * size] for i in changed)
                    head['count'] = len(changed)
                bounds = None
                if name == 'POSITION':
                    bounds = position_bounds(parser, raw) if changed is not None else (head['min'], head['max'])
                out['attributes'][name] = writer.add(raw, head, 34962, bounds)

            if index_bytes is not None:
                size = len(attrs)
                if size <= 65536:
                    index_type = 5123
                    index_bytes = array('H', (v[0] for v in struct.iter_unpack('<I', index_bytes))).tobytes()
                else:
                    index_type = 5125
                out['indices'] = writer.add(index_bytes, dict(componentType=index_type, type='SCALAR', count=tris*3), 34963)
            elif 'indices' in source:
                index = source['indices']
                out['indices'] = writer.add(model.accessor(index)[1], source_accessors[index], 34963)

    for image, variant in zip(result.get('images', []), textures):
        image.pop('bufferView', None)
        image.pop('mimeType', None)
        image['uri'] = '../Textures/' + Path(variant['path']).name
    return writer.finish(result), problems


def primitive_budgets(doc, target):
    counts = {(i, j): triangle_count(doc, primitive) for i, mesh in enumerate(doc['meshes'])
              for j, primitive in enumerate(mesh['primitives'])}
    total = sum(counts.values())
    if total <= target:
        return counts
    # Small submeshes are retained as material/part islands. Allocate the rest proportionally.
    minimum = {key: min(96, count) for key, count in counts.items()}
    room = max(0, target - sum(minimum.values()))
    adjustable = total - sum(minimum.values())
    if adjustable == 0:
        return counts
    return {key: min(count, minimum[key] + round(room * (count - minimum[key]) / adjustable))
            for key, count in counts.items()}


def state_path(identifier):
    return OUTPUT / 'Reports' / 'Results' / f'{identifier}.json'


def current(identifier, fingerprint=None):
    path = state_path(identifier)
    if not path.is_file():
        return None
    item = json.loads(path.read_text(encoding='utf-8-sig'))
    if item.get('schema') != VERSION or (fingerprint and item.get('fingerprint') != fingerprint):
        return None
    for entry in item.get('variants', []) + item.get('textureVariants', []):
        file = ROOT / entry['path']
        if not file.is_file():
            return None
        if entry.get('sha256') and digest(file.read_bytes()) != entry['sha256']:
            return None
    return item


def optimize(identifier, model_path):
    if identifier == PILOT and current(identifier):
        print(f'{identifier}: already current (pilote pr?serv?).', flush=True)
        return
    model = Gltf(model_path)
    validate_supported(model.doc)
    before = source_metrics(model, identifier, False)
    target = before['target']
    max_texture = 2048 if identifier in {'M-01', 'V-01', 'VehicleOverview'} else 1024
    fingerprint = digest(f'{model.hash()}|{toolkit_fingerprint()}|{target}|{max_texture}'.encode())
    if existing := current(identifier, fingerprint):
        print(f'{identifier}: already current ({existing["variants"][0]["triangles"]} triangles).', flush=True)
        return
    textures = texture_variants(model, max_texture)
    near = min(target, before['triangles'])
    levels = [(model, target), (None, round(near * .45)), (None, round(near * .18))]
    warnings = []
    variants = []
    exe = native_tool()
    with tempfile.TemporaryDirectory(prefix='bugatti-mesh-') as folder:
        for lod, (source, budget) in enumerate(levels):
            source = source or lod0
            print(f'{identifier}: LOD{lod}, target {budget}', flush=True)
            path = OUTPUT / ('Models' if lod == 0 else 'Meshes') / (f'{identifier}.glb' if lod == 0 else f'{identifier}-LOD{lod}.glb')
            content, notes = emit_geometry(source, primitive_budgets(source.doc, budget), textures, exe, Path(folder))
            atomic(path, content)
            verified = Gltf(path)
            metrics = source_metrics(verified, identifier, False)
            if len(verified.doc['meshes']) != before['meshes'] or metrics['materials'] != before['materials']:
                raise ValueError('Mesh/material layout changed unexpectedly.')
            extent_delta = max(abs(a-b) / a for a, b in zip(before['dimensions'], metrics['dimensions']) if a > 1e-6)
            if extent_delta > .02:
                notes.append(f'Écart maximal de dimensions LOD{lod}: {extent_delta:.1%}.')
            if metrics['triangles'] > budget * 1.1:
                notes.append(f'LOD{lod}: objectif {budget} dépassé ({metrics["triangles"]}).')
            warnings.extend(notes)
            variants.append(dict(lod=lod, path=relative(path), budget=budget, bytes=len(content),
                                 sha256=digest(content), dimensions=metrics['dimensions'],
                                 vertices=metrics['vertices'], triangles=metrics['triangles'],
                                 geometryBytes=metrics['geometryBytes'], dimensionDrift=round(extent_delta, 6)))
            if lod == 0:
                lod0 = verified

    unique = {item['path']: item['bytes'] for item in textures}
    write_json(state_path(identifier), dict(schema=VERSION, id=identifier, fingerprint=fingerprint,
        sourceHash=model.hash(), toolkitHash=toolkit_fingerprint(), before=before, variants=variants,
        textureVariants=textures, optimizedBytes=sum(v['bytes'] for v in variants) + sum(unique.values()),
        status='Contrôle visuel requis', warnings=warnings))




def audit():
    rows = []
    for identifier, path in model_sources():
        model = Gltf(path)
        before = source_metrics(model, identifier, True)
        before['sourceHash'] = model.hash()
        directory = path.parent
        image = next((p for p in sorted(directory.iterdir()) if p.suffix.lower() in {'.png', '.jpg', '.jpeg'}), None)
        audio = next(iter(sorted(directory.glob('*.mp3'))), None)
        title = directory.name.split('_', 1)[-1]
        title = re.sub(r'(?<=[a-z])(?=[A-Z])', ' ', title)
        rows.append(dict(id=identifier, name=title, source=relative(path), before=before,
                         image=relative(image) if image else '', audio=relative(audio) if audio else ''))
        print(f'{identifier}: {before["triangles"]:,} triangles; {before["vertices"]:,} vertices.', flush=True)
    doc = dict(schema=VERSION, models=rows)
    write_json(OUTPUT / 'Reports' / 'SourceAudit.json', doc)


def approval():
    file = OUTPUT / 'Reports' / 'PilotApproval.json'
    if not file.is_file():
        return False
    stamp = json.loads(file.read_text(encoding='utf-8-sig'))
    result = current(PILOT)
    if not result or stamp.get('fingerprint') != result['fingerprint']:
        return False
    source = dict(model_sources())[PILOT]
    return Gltf(source).hash() == result['sourceHash']


def export():
    source = OUTPUT / 'Reports' / 'SourceAudit.json'
    if not source.is_file():
        audit()
    approved = approval()
    import_report = OUTPUT / 'Reports' / 'UnityImportAudit.json'
    imports = {}
    if import_report.is_file():
        imports = {entry['id']: entry for entry in json.loads(import_report.read_text(encoding='utf-8-sig'))['models']}
    rows = json.loads(source.read_text(encoding='utf-8-sig'))['models']
    fields = ('id', 'name', 'source', 'format', 'fileBytes', 'sourceBytes', 'meshes', 'vertices', 'triangles',
              'sceneTriangles', 'submeshes', 'materials', 'textures', 'textureDetails', 'dimensionsMeters',
              'animations', 'meshInstances', 'repeatedInstances', 'duplicateMeshes', 'shaderFeatures',
              'geometryBytes', 'rgbaMipBytes', 'complexity', 'target', 'optimizedTriangles', 'optimizedBytes',
              'reductionPercent', 'LOD', 'optimizedTextures', 'status', 'warnings', 'unityImportedTriangles', 'unityImportedVertices',
              'unityOptimizedTriangles', 'unityOptimizedVertices')
    records = []
    paths = []
    for item in rows:
        identifier, before = item['id'], item['before']
        optim = current(identifier)
        state = 'En attente'
        failure = OUTPUT / 'Reports' / 'Results' / f'{identifier}-error.json'
        notes = json.loads(failure.read_text(encoding='utf-8-sig'))['warnings'] if failure.is_file() else []
        item.update(optimizedModel='', optimizedPrefab='', optimizedTriangles=0, reductionPercent=0,
                    dimensions=before['dimensions'], sourceTriangles=before['triangles'])
        if identifier == 'M-13':
            notes.append('Audio identique à M-12 selon l’audit initial.')
        if optim:
            variants = optim['variants']
            lod0 = variants[0]
            candidate = OUTPUT / 'Prefabs' / (identifier + '.prefab')
            receipt_path = OUTPUT / 'Reports' / 'Results' / f'{identifier}-prefab.json'
            receipt = json.loads(receipt_path.read_text(encoding='utf-8-sig')) if receipt_path.is_file() else {}
            prefab_current = candidate.is_file() and receipt.get('fingerprint') == optim['fingerprint']
            state = 'Prefab généré, contrôle visuel requis' if prefab_current else optim['status']
            if identifier == PILOT and approved:
                state = 'Pilote approuvé par l’utilisateur'
            item.update(optimizedModel=lod0['path'], optimizedPrefab=relative(candidate) if prefab_current else '',
                        optimizedTriangles=lod0['triangles'], dimensions=lod0['dimensions'],
                        reductionPercent=round(100 * (1-lod0['triangles']/before['triangles']), 2),
                        variants=variants, textureVariants=optim['textureVariants'], fingerprint=optim['fingerprint'])
            notes.extend(optim['warnings'])
            if optim['sourceHash'] != before.get('sourceHash', optim['sourceHash']) or (identifier != PILOT and optim['toolkitHash'] != toolkit_fingerprint()):
                state = 'Résultat à régénérer'
                item['optimizedPrefab'] = ''
        if notes and failure.is_file():
            state = 'Erreur de traitement'
        item.update(status=state, warnings=notes)
        textures = '; '.join(f'{t["name"]}: {t["width"]}x{t["height"]} ({"/".join(t["roles"])})' for t in before['images'])
        derived_textures = '; '.join(
            f'{"/".join(t["roles"])}: {t["width"]}x{t["height"]}, {"sRGB" if t["srgb"] else "linéaire"}'
            for t in item.get('textureVariants', []))
        lod = '; '.join(f'{v["lod"]}: {v["triangles"]}' for v in item.get('variants', []))
        unity = imports.get(identifier, {})
        record = {key: before.get(key, '') for key in fields}
        record.update(id=identifier, name=item['name'], source=item['source'], sourceBytes=before['totalBytes'],
                      textureDetails=textures, dimensionsMeters=' × '.join(map(str, before['dimensions'])),
                      shaderFeatures='; '.join(before['materialExtensions']) + f'; alpha={before["alphaMaterials"]}',
                      optimizedTriangles=item['optimizedTriangles'] or '', optimizedBytes=optim['optimizedBytes'] if optim else '',
                      reductionPercent=item['reductionPercent'] if optim else '', LOD=lod, status=state,
                      optimizedTextures=derived_textures, warnings='; '.join(notes),
                      unityImportedTriangles=unity.get('sourceTriangles', '') if unity.get('sourceLoaded') else '',
                      unityImportedVertices=unity.get('sourceVertices', '') if unity.get('sourceLoaded') else '',
                      unityOptimizedTriangles=unity.get('optimizedTriangles', '') if unity.get('optimizedLoaded') else '',
                      unityOptimizedVertices=unity.get('optimizedVertices', '') if unity.get('optimizedLoaded') else '')
        records.append(record)
        paths.append(item)
    stream = io.StringIO(newline='')
    writer = csv.DictWriter(stream, fieldnames=fields, delimiter=';')
    writer.writeheader()
    writer.writerows(records)
    atomic(OUTPUT / 'Reports' / 'OptimizationReport.csv', stream.getvalue().encode('utf-8-sig'))
    write_json(OUTPUT / 'Reports' / 'ExhibitCatalog.json', dict(schema=VERSION, models=paths))

    def text(value):
        return str(value).replace('|', r'\|').replace('\n', ' ') if value != '' else '—'

    columns = ('id', 'triangles', 'target', 'optimizedTriangles', 'reductionPercent', 'sourceBytes',
               'optimizedBytes', 'materials', 'LOD', 'status')
    labels = ('ID', 'Triangles source', 'Budget', 'Triangles LOD0', 'Réduction %', 'Octets source + dépendances',
              'Octets dérivés + textures', 'Matériaux', 'LOD mesurés', 'Statut')
    lines = ['# Optimisation géométrique Bugatti W16 VR', '',
             'Les colonnes source proviennent des fichiers glTF et GLB. Les budgets sont indicatifs.',
             'Les dimensions sont les bornes transformées de la scène glTF par défaut, en mètres glTF.',
             'Les tailles optimisées incluent les LOD générés et les fichiers image partagés dans le modèle.',
             'La résolution Android effective, la compression ASTC et les mesures Unity relèvent de l’import Editor.',
             'La mémoire RGBA avec mipmaps est une estimation avant compression. Les valeurs ne prédisent pas la fréquence Quest 2.',
             '', '| ' + ' | '.join(labels) + ' |', '| ' + ' | '.join(['---'] * len(labels)) + ' |']
    lines.extend('| ' + ' | '.join(text(row[col]) for col in columns) + ' |' for row in records)
    lines.extend(['', '## Textures, dimensions et avertissements', ''])
    for row in records:
        before_textures = text(row['textureDetails'])
        after_textures = f' · Dérivées {text(row["optimizedTextures"])}' if row['optimizedTextures'] else ''
        lines.append(f'- **{row["id"]}** · {text(row["dimensionsMeters"])} m · {before_textures}{after_textures} · {text(row["warnings"])}')
    lines.extend(['', 'Les données détaillées par fichier, les estimations de mémoire et les mesures Unity disponibles figurent dans le CSV.',
                  'Le catalogue JSON relie les modèles aux médias et conserve le statut de chaque prefab.', ''])
    atomic(OUTPUT / 'Reports' / 'OptimizationReport.md', '\n'.join(lines).encode('utf-8'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('command', choices=('analyze', 'optimize', 'approve', 'export'))
    parser.add_argument('model', nargs='?')
    args = parser.parse_args()
    if args.command == 'analyze':
        audit()
    elif args.command == 'approve':
        result = current(PILOT)
        if not result or \
                result['sourceHash'] != Gltf(dict(model_sources())[PILOT]).hash():
            raise ValueError('Reproduisez un pilote valide avant de l’approuver.')
        receipt = OUTPUT / 'Reports' / 'Results' / f'{PILOT}-prefab.json'
        if not (OUTPUT / 'Prefabs' / f'{PILOT}.prefab').is_file() or not receipt.is_file() or \
                json.loads(receipt.read_text(encoding='utf-8-sig')).get('fingerprint') != result['fingerprint']:
            raise ValueError('Prefab pilote et re?u Unity correspondant requis.')
        write_json(OUTPUT / 'Reports' / 'PilotApproval.json', dict(fingerprint=result['fingerprint']))
    elif args.command == 'optimize':
        sources = dict(model_sources())
        if args.model != PILOT and not approval():
            raise ValueError('Le pilote M-04 doit être approuvé avant de traiter les autres modèles.')
        ids = [i for i in sources if i != PILOT] if args.model == 'all' else args.model.split(',')
        failures = []
        for identifier in ids:
            if identifier not in sources:
                raise ValueError(f'Unknown model: {identifier}')
            failure = OUTPUT / 'Reports' / 'Results' / f'{identifier}-error.json'
            try:
                optimize(identifier, sources[identifier])
                failure.unlink(missing_ok=True)
            except (OSError, ValueError, RuntimeError, subprocess.CalledProcessError) as error:
                warning = f'{identifier}: {error}'
                write_json(failure, dict(warnings=[warning]))
                print(warning, flush=True)
                failures.append(warning)
        export()
        if failures:
            raise RuntimeError(f'{len(failures)} modèle(s) en erreur. Consultez le rapport.')
        return
    export()


if __name__ == '__main__':
    main()

