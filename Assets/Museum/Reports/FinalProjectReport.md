# Bugatti W16 — rapport final

Audit calculé dans Unity Editor.

**Scène** Assets/Scenes/BugattiMuseum.unity • **Unity** 6000.3.24f1

22 expositions • 21 saisissables • 22 étiquettes • 22 images • 21 narrations.

Triangles LOD0 / LOD1 / LOD2 • 986 820 / 442 250 / 177 128.

Architecture • bâtiment et XR existants, trois zones, panneau détaillé et audio partagés.

Sources et prefabs optimisés protégés. Sauvegardes dans Backups/Phase7-8-Before.

Le budget cible de 72 FPS (13,9 ms) reste à mesurer au casque.

## Expositions, XR et Android

- URP mobile • m_RenderScale = 0,90
- URP mobile • m_MSAA = 2
- URP mobile • m_SupportsHDR = False
- URP mobile • m_MainLightShadowsSupported = True
- URP mobile • m_MainLightShadowmapResolution = 1024
- URP mobile • m_AdditionalLightsRenderingMode = 1
- URP mobile • m_AdditionalLightsPerObjectLimit = 4
- URP mobile • m_AdditionalLightShadowsSupported = False
- URP mobile • m_ShadowDistance = 25,00
- URP mobile • m_RequireDepthTexture = False
- URP mobile • m_RequireOpaqueTexture = False
- URP mobile • m_UseSRPBatcher = True
- URP mobile • mode 0 • 0 renderer features
- Caméra XR • post-traitement False
- Télédéplacement • 66 zones
- Zone_A_Reception • 1 expositions
- Zone_B_Mechanical • 17 expositions
- Zone_C_Automotive • 4 expositions
- M-01 • Ensemble moteur et boîte • Zone_B_Mechanical
- M-02 • Bloc-moteur • Zone_B_Mechanical
- M-03 • Culasse et arbres à cames • Zone_B_Mechanical
- M-04 • Vilebrequin • Zone_B_Mechanical
- M-05 • Collecteur d’admission • Zone_B_Mechanical
- M-06 • Pompe auxiliaire • Zone_B_Mechanical
- M-07 • Rampe de fluide et raccords • Zone_B_Mechanical
- M-08 • Pistons • Zone_B_Mechanical
- M-09 • Bielles • Zone_B_Mechanical
- M-10 • Turbocompresseurs • Zone_B_Mechanical
- M-11 • Collecteur d’échappement • Zone_B_Mechanical
- M-12 • Échangeur de suralimentation • Zone_B_Mechanical
- M-13 • Radiateur • Zone_B_Mechanical
- M-14 • Injecteurs • Zone_B_Mechanical
- M-15 • Bougies d’allumage • Zone_B_Mechanical
- M-16 • Volant moteur et embrayage • Zone_B_Mechanical
- M-17 • Boîte de vitesses • Zone_B_Mechanical
- V-01 • Essieu avant • Zone_C_Automotive
- V-06 • Roue complète • Zone_C_Automotive
- V-07 • Siège sport • Zone_C_Automotive
- V-08 • Tableau de bord • Zone_C_Automotive
- VehicleOverview • Véhicule complet • Zone_A_Reception
- Dépendances de scène • 398 • MeshCollider actifs 24
- Resources • Assets/XRI/Settings/Resources/InteractionLayerSettings.asset, Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset
- StreamingAssets • False • Addressables • False
- Android • Bugatti W16 VR Museum (com.UnityTechnologies.com.unity.template.urpblank) • 1.0.0 / 1
- Android • ARM64, IL2CPP, API 29/36, Vulkan, OpenGLES3
- Profil Android • Assets/Scenes/BugattiMuseum.unity
- OpenXR renderMode • 1

## Lumières et changements

- _Level/Light_01/Spotlight • Point Realtime • intensité 5,00 • portée 12,0 m • None • active True • proche de Zone_B_Mechanical • éclairage local estimé
- _Level/Light_01/Spotlight • Point Realtime • intensité 5,00 • portée 12,0 m • None • active True • proche de Zone_A_Reception • éclairage local estimé
- _Level/Light_01/Spotlight • Point Realtime • intensité 5,00 • portée 12,0 m • None • active True • proche de Zone_B_Mechanical • éclairage local estimé
- _Level/Room_Big_Part_03/Light_01/Spotlight • Point Realtime • intensité 5,00 • portée 12,0 m • None • active True • proche de Zone_B_Mechanical • éclairage local estimé
- _Level/Room_Big_Part_03/Light_01/Spotlight • Point Realtime • intensité 5,00 • portée 12,0 m • None • active True • proche de Zone_B_Mechanical • éclairage local estimé
- _Level/Room_Big_Part_03/Light_01/Spotlight • Point Realtime • intensité 5,00 • portée 12,0 m • None • active True • proche de Zone_B_Mechanical • éclairage local estimé
- _Level/Room_Big_Part_03/Light_01/Spotlight • Point Realtime • intensité 5,00 • portée 12,0 m • None • active True • proche de Zone_B_Mechanical • éclairage local estimé

## Textures Android

- Assets/Optimized/Textures/faef2f8e5bf3041d8604d377-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/dfe40ecee5c4c89b2baca23a-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/cbc2649adc506247dd1b1f66-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/a9becf3380c926a3fcf96ac4-srgb.png • ASTC_6x6 2048px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/1c9f7de64a99d06fb9d28d45-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/61339993aa0abd5212b75162-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/d2c56474b5e4f3c996a5cbf1-srgb.png • ASTC_6x6 2048px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/749224b6a263033efebd6bca-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/a5e78c89f8aeb0f8356dd462-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/5a58d7317c9c52430d0b625e-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/2c279681bb0ab6285dc16b29-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/e843a8d1d156052d03e0ad61-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/bc08567cf9c421393cb2e307-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/5a16e4ca0b275e8f58c79126-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/8880618dc485942a31ff128f-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/befa6274ecfae35ebb3e8029-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/75af7a0a760f084501cb9e73-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/f9b7d602767fd3b177665a0b-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/f4115178acb75b1d8d015e86-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/e444ff03b420f0f9fa2607ab-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/4c3cfa164fc3f5c00eb7a99d-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/19cd669f030988f9683d3964-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/4e566932fedbf8f59677bab5-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/ea10e1b6965cd41e01f5e040-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/35c246490f206dfc21660576-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/fe27e3e568a19312aef46e48-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/300bd385397c6f8e5b75d90b-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/4bb5ba1e353f4fdc9e3bcb2a-srgb.png • ASTC_6x6 2048px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/57f87526855ccb42dbf354ff-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/db4bd8ef5b1f7b8ad5b8be99-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/b3f274e6506fccc471e45471-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/97214c3c496bcc945c230956-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/f3fa5194c231f036dfb7b07f-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/d86ef11f50f3b3c59d9fe3e5-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/eb59f79b3c4296bda8c2fa00-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/de63cdbd7498bb14b36b4699-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/b6a3cba8db6faac4ed23b9db-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/5ef06c6fa0a920ed66e2853b-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/0b7f96c6922bc4f4c586bbbe-normal.png • ASTC_4x4 2048px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/fc47820f2aafec5ab74dfe58-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/eef9630513c101503b86abe2-srgb.png • ASTC_6x6 2048px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/5d7cc08bdbc8c53b92a2c60f-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/75abc4076ec2a85b2f1faec3-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/f111bb956e174c20be966fcb-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/19173ea8c8ee99c1512fa4ba-srgb.png • ASTC_6x6 2048px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/8171f0cbcdb78bda24df5e8c-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/ffbe89770bbfcf92be96f707-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/992def86ba3b7367eed61981-srgb.png • ASTC_6x6 2048px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/b2ac81c71563106b413db3bf-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/1073a39930f9b187f1785d96-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/197a78ab1a6a3f0e9731a5a8-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/d0bf3e9b6b1b1462c981acea-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/18c10611ceb4e23884e46761-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/c7b04c1e033454cd1d2ad8eb-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/69dc81ac0974bb819ac8ba7f-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/ba80af4698530d3e0807057b-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/2810ce95ee1841b15125e207-normal.png • ASTC_4x4 1024px • mipmaps True • Read/Write False • NormalMap
- Assets/Optimized/Textures/51b7e8395bb10a76535c788e-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/68d5c2b9a00b7787cc4c02ae-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/f0b3958b922c89d5fcdeaaaa-srgb.png • ASTC_6x6 2048px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/1c8b41cdd65b376fff0c8967-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/830d74fe1d49788fb6c66d3c-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/96d878dde8bd5f303d7a454e-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/1396691c42284891741e960c-srgb.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default
- Assets/Optimized/Textures/2a60814cb5c59886eaebf12e-linear.png • ASTC_6x6 1024px • mipmaps True • Read/Write False • Default

## Validation et build

- M-13 • narration indisponible.
- OpenXR Project Validation • Using the Screen Space Ambient Occlusion render feature results in significant performance overhead when the application is running natively on device. Disabling or removing that render feature is recommended.
- OpenXR Project Validation • [Optional] Latency Optimization is recommended to be set to <b>Prioritize Input Polling</b> when Meta Quest support is enabled.
- BuildReport • Succeeded, 0 erreurs, 3 avertissements
- Journal • Builds\Android\Candidate-20261207-225018-265\BuildReport.txt
- Asset inclus • Assets/Optimized/Models/M-01.glb • 7,18 Mio
- Asset inclus • Assets/Optimized/Textures/0b7f96c6922bc4f4c586bbbe-normal.png • 5,33 Mio
- Asset inclus • Assets/Optimized/Models/VehicleOverview.glb • 5,31 Mio
- Asset inclus • Assets/Optimized/Models/M-02.glb • 4,39 Mio
- Asset inclus • Assets/Optimized/Models/M-17.glb • 4,19 Mio
- Asset inclus • Assets/Optimized/Models/M-03.glb • 4,18 Mio
- Asset inclus • Assets/Optimized/Meshes/M-01-LOD1.glb • 3,82 Mio
- Asset inclus • Assets/Optimized/Models/V-01.glb • 3,37 Mio
- Asset inclus • Assets/Optimized/Models/M-16.glb • 3,16 Mio
- Asset inclus • Assets/Optimized/Models/M-10.glb • 2,99 Mio
- Asset inclus • Assets/Optimized/Models/V-08.glb • 2,78 Mio
- Asset inclus • Assets/Optimized/Models/M-11.glb • 2,73 Mio
- Asset inclus • Assets/Optimized/Meshes/VehicleOverview-LOD1.glb • 2,72 Mio
- Asset inclus • Assets/Optimized/Models/V-07.glb • 2,60 Mio
- Asset inclus • Assets/Optimized/Textures/eef9630513c101503b86abe2-srgb.png • 2,38 Mio
- package: name='com.UnityTechnologies.com.unity.template.urpblank' versionCode='1' versionName='1.0.0' platformBuildVersionName='16' platformBuildVersionCode='36' compileSdkVersion='36' compileSdkVersionCodename='16'
- uses-permission: name='android.permission.INTERNET'
- uses-permission: name='org.khronos.openxr.permission.OPENXR'
- uses-permission: name='org.khronos.openxr.permission.OPENXR_SYSTEM'
- uses-permission: name='com.UnityTechnologies.com.unity.template.urpblank.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION'
- launchable-activity: name='com.unity3d.player.UnityPlayerGameActivity'  label='' icon=''
- native-code: 'arm64-v8a'
- Signature APK v?rifi?e ? Signer #1 certificate DN: C=US, O=Android, CN=Android Debug
Signer #1 certificate SHA-256 digest: 9c722b365ae839e7fc7081dce8a4c841221c70b2d1ab6fa670dcd4ebfb23c11a
Signer #1 certificate SHA-1 digest: 3a70ce54f913bff207d0d413b3cc9081d600fe5d
Signer #1 certificate MD5 digest: 3c2a4048a7063f431e1cf05e8e6769d5
- Builds/Android/Bugatti_W16_VR_v1.0.apk • 173535119 octets
- SHA-256 • c4223af557facfea264af557f9c06e8ca97c0c10a6d4159f70dfd984d2414f85

## Livrables et sauvegardes

- Trois outils Editor dans Assets/Scripts/Editor/Finalization.
- Le profil Android, l’asset Mobile_RPAsset, la scène cible et les imports audio peuvent être mis à jour par les commandes Editor.
- Sauvegardes sous Backups/Phase7-8-Before.
- Procédure ADB et checklist dans Quest2-Test.md.
