# Installation et recette sur Meta Quest 2

1. Activez le mode développeur du casque dans l’application Meta Horizon avec un compte autorisé. Connectez un câble USB de données et acceptez le débogage USB dans le casque.
2. Dans PowerShell à la racine du projet, vérifiez qu’ADB affiche l’état **device**. Si l’état est **unauthorized**, validez l’invite dans le casque.
3. Installez l’APK après sa génération. L’option `-r` conserve les données d’une installation existante de même signature. Si les signatures diffèrent, demandez une décision avant toute désinstallation.
4. Lancez **Bugatti W16 VR Museum** depuis la bibliothèque du casque, filtre **Sources inconnues** ou **Unknown Sources**.

```powershell
$adb = 'C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe'
& $adb devices -l
& $adb install -r 'Builds\Android\Bugatti_W16_VR_v1.0.apk'
& $adb logcat -d -s Unity AndroidRuntime OpenXR | Set-Content -Encoding UTF8 'Builds\Android\Quest2-logcat.txt'
```

| Contrôle casque | Critère |
|---|---|
| Démarrage et suivi | Le musée s’ouvre directement. Les deux yeux rendent correctement. La tête et les deux manettes sont suivies. |
| Parcours | Stick gauche, crans de 30°, téléportation, collisions au sol et contre les murs. Les trois zones restent accessibles. |
| Contenu | Les 22 stands sont présents. Inspecter la silhouette de près et les transitions LOD en s’éloignant. Le véhicule reste fixe. |
| Saisie | Tester Grip à proximité et à distance. Tourner, relâcher, reprendre pendant le délai, attendre le retour et tester le bouton de remise en place. Vérifier une grande pièce près d’un mur. |
| Interfaces | Gâchette sur une étiquette. Vérifier lisibilité, orientation, image, fermeture et changement d’exposition. |
| Audio | Tester lecture, pause, reprise, arrêt et exclusivité. Vérifier le statut du radiateur M-13. |
| Éclairage et performance | Vérifier la lisibilité des pièces, les ombres, la fluidité des déplacements et de la saisie. Mesurer CPU, GPU et mémoire avec une session de profilage distincte. Viser 72 FPS, soit 13,9 ms par image. |

La validation Editor contrôle les références et la configuration. Les tests ci-dessus exigent le casque. Une session Profiler connectée nécessite un build de profilage distinct de l’APK final.

