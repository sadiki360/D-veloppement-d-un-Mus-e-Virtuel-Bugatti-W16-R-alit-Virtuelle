using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Bugatti.Optimization
{
    internal static class BugattiModelOptimizerEditor
    {
        const string Menu = "Bugatti Tools/Optimization/";
        const string Driver = "Assets/Scripts/Editor/Optimization/gltf_optimizer.py";
        const string Pilot = "M-04";
        static Worker worker;

        [MenuItem(Menu + "Analyze All Models", priority = 100)]
        static void Analyze() => Start("analyze", null, () =>
        {
            BugattiOptimizedAssets.Measure(false);
            Start("export", null);
        });

        [MenuItem(Menu + "Optimize Selected Model", priority = 101)]
        static void OptimizeSelected()
        {
            var path = AssetDatabase.GetAssetPath(Selection.activeObject);
            var id = BugattiOptimizedAssets.ReadCatalog().models
                .SingleOrDefault(item => item.source == path || item.optimizedModel == path ||
                    item.optimizedPrefab == path)?.id;
            if (string.IsNullOrEmpty(id))
            {
                Debug.LogWarning("[Bugatti Optimization] Sélectionnez un fichier modèle sous Assets/Pieces.");
                return;
            }
            Start("optimize", id, () => Generate(id));
        }

        [MenuItem(Menu + "Optimize All Models", priority = 102)]
        static void OptimizeAll()
        {
            if (!CanRun())
                return;
            var pilot = BugattiOptimizedAssets.ReadCatalog().models.SingleOrDefault(item => item.id == Pilot);
            if (pilot == null || string.IsNullOrEmpty(pilot.fingerprint) ||
                !BugattiOptimizedAssets.ValidatePilot(pilot))
            {
                Debug.LogWarning("[Bugatti Optimization] Générez et validez le prefab pilote M-04 avant le lot.");
                return;
            }

            if (!EditorUtility.DisplayDialog("Validation visuelle du pilote M-04",
                "Confirmez que vous avez comparé le pilote au modèle original, vérifié sa silhouette et ses matériaux, " +
                "et que vous autorisez maintenant le traitement des 22 modèles.",
                "Pilote validé • traiter le lot", "Annuler"))
                return;
            Start("approve", null, () => Start("optimize", "all", () => Generate(null)));
        }

        [MenuItem(Menu + "Generate Optimized Prefabs", priority = 103)]
        static void GeneratePrefabs()
        {
            if (CanRun())
                Try(() => Generate(null));
        }

        static void Generate(string id)
        {
            BugattiOptimizedAssets.Generate(id);
            BugattiOptimizedAssets.Measure(true);
            Start("export", null);
        }

        [MenuItem(Menu + "Validate Optimized Models", priority = 104)]
        static void Validate()
        {
            if (CanRun())
                Try(() =>
                {
                    BugattiOptimizedAssets.Measure(true);
                    Start("export", null);
                });
        }

        [MenuItem(Menu + "Export Optimization Report", priority = 105)]
        static void Export() => Start("export", null);

        static bool CanRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Bugatti Optimization] Quittez le Play Mode.");
                return false;
            }
            if (worker == null)
                return true;
            Debug.LogWarning("[Bugatti Optimization] Un traitement est déjà en cours.");
            return false;
        }

        static void Start(string command, string argument, Action onSuccess = null)
        {
            if (!CanRun())
                return;
            Try(() =>
            {
                worker = new Worker(command, argument, onSuccess);
                EditorApplication.update += Poll;
                AssemblyReloadEvents.beforeAssemblyReload += CancelForReload;
                EditorApplication.quitting += CancelForReload;
            });
        }

        static void Poll()
        {
            var current = worker;
            if (current == null)
                return;
            current.Flush();
            if (current.HasExited)
            {
                var success = Finish(false);
                AssetDatabase.Refresh();
                if (success)
                    Try(() => current.OnSuccess?.Invoke());
                return;
            }
            if (EditorUtility.DisplayCancelableProgressBar("Bugatti Optimization", current.Message, current.Progress))
            {
                Finish(true);
                AssetDatabase.Refresh();
            }
        }

        static void CancelForReload() => Finish(true);

        static bool Finish(bool cancel)
        {
            var current = worker;
            if (current == null)
                return false;
            worker = null;
            EditorApplication.update -= Poll;
            AssemblyReloadEvents.beforeAssemblyReload -= CancelForReload;
            EditorApplication.quitting -= CancelForReload;
            EditorUtility.ClearProgressBar();
            try
            {
                if (cancel)
                {
                    current.Cancel();
                    Debug.LogWarning("[Bugatti Optimization] Traitement annulé. Les modèles terminés restent réutilisables.");
                    return false;
                }
                var code = current.Complete();
                if (code == 0)
                {
                    Debug.Log("[Bugatti Optimization] " + current.Command + " terminé. Rapports dans Assets/Optimized/Reports.");
                    return true;
                }
                Debug.LogError($"[Bugatti Optimization] {current.Command} a échoué (code {code}). Consultez les détails précédents.");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
            finally
            {
                current.Dispose();
            }
            return false;
        }

        static void Try(Action action)
        {
            try { action(); }
            catch (Exception error) { Debug.LogException(error); }
        }

        sealed class Worker : IDisposable
        {
            readonly Process process;
            readonly ConcurrentQueue<(string line, bool error)> output = new();
            readonly int total;
            int completed;
            public string Command { get; }
            public Action OnSuccess { get; }
            public string Message { get; private set; }
            public bool HasExited => process.HasExited;
            public float Progress => Mathf.Min(.98f, (float)completed / total);

            public Worker(string command, string argument, Action onSuccess)
            {
                Command = command;
                OnSuccess = onSuccess;
                total = command == "analyze" || argument == "all" ? 22 : 1;
                Message = $"{command} {argument}".Trim();
                var root = Path.GetDirectoryName(Application.dataPath);
                var path = Path.Combine(root, Driver);
                var custom = Environment.GetEnvironmentVariable("BUGATTI_PYTHON");
                var executables = string.IsNullOrEmpty(custom) ? new[] { "python.exe", "py.exe" } : new[] { custom };
                foreach (var executable in executables)
                {
                    var args = executable == "py.exe" ? "-3 " : "";
                    var info = new ProcessStartInfo(executable, $"{args}\"{path}\" {command} {argument}")
                    {
                        WorkingDirectory = root,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = System.Text.Encoding.UTF8,
                        StandardErrorEncoding = System.Text.Encoding.UTF8,
                    };
                    info.EnvironmentVariables["PYTHONUTF8"] = "1";
                    info.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"] = "1";
                    info.EnvironmentVariables["BUGATTI_UNITY_DATA"] = EditorApplication.applicationContentsPath;
                    try { process = Process.Start(info); }
                    catch (System.ComponentModel.Win32Exception) { continue; }
                    break;
                }
                if (process == null)
                    throw new InvalidOperationException("Python 3.10+ introuvable. Configurez BUGATTI_PYTHON si nécessaire.");
                process.OutputDataReceived += (_, e) => Enqueue(e.Data, false);
                process.ErrorDataReceived += (_, e) => Enqueue(e.Data, true);
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }

            void Enqueue(string line, bool isError)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    output.Enqueue((line, isError));
            }

            public void Flush()
            {
                while (output.TryDequeue(out var entry))
                {
                    Message = entry.line;
                    if (entry.line.EndsWith("vertices.", StringComparison.Ordinal) ||
                        entry.line.Contains("LOD0, target") || entry.line.Contains("already current"))
                        completed++;
                    if (entry.error)
                        Debug.LogWarning("[Bugatti Optimization] " + entry.line);
                    else
                        Debug.Log("[Bugatti Optimization] " + entry.line);
                }
            }

            public int Complete()
            {
                process.WaitForExit();
                Flush();
                return process.ExitCode;
            }

            public void Cancel()
            {
                if (process.HasExited)
                    return;
                var info = new ProcessStartInfo("taskkill.exe", $"/PID {process.Id} /T /F")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using var killer = Process.Start(info);
                killer?.WaitForExit(3000);
                if (!process.HasExited)
                    process.Kill();
                process.WaitForExit(3000);
            }

            public void Dispose() => process.Dispose();
        }
    }
}

