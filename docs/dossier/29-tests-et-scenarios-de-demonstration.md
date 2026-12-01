# 29. Tests et scénarios de démonstration

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

## 29.1 Trois niveaux de test

- **Unitaires** (xUnit, `dotnet test`): un fichier par classe, `NomDeLaClasseTests.cs`.
- Obligatoires pour fusionner une branche;
- **Intégration**: le pipeline du service avec de faux capteurs (9.6);
- **Scénarios**: S1 à S10 ci-dessous, dans la machine virtuelle, avec le service installé (9.5)
- et l'interface lancée en administrateur. Couverture: D01 par S1 et S2, D02 et D03 par S2, D04 par S5, D05 par S6, D06 par S3, D07 par S4, D08 par S7, D09 par S2, D10 par S1 à S3, D11 par S8, D12 par S9, l'autonomie par S10.

## 29.2 Préparation de la VM de laboratoire

1. VM Windows 10 ou 11, SDK.NET 10, instantané `propre-depart` pris **avant** toute installation de jArvIs (7.2);
2. dossier `C:\jarvis-lab` contenant un fichier vide `JARVIS-LAB.marker`; exclusion de ce dossier dans Defender: `Add-MpPreference -ExclusionPath 'C:\jarvis-lab'` (PowerShell administrateur);
3. **build Debug** du service (nécessaire pour `EventInjector`, 29.3), installé avec `sc.exe` (9.5); interface lancée en administrateur;
4. règles copiées: `robocopy rules "%ProgramData%\jArvIs\rules" /E`; `rules/intel/bad-ips.txt` contient `203.0.113.50`;
5. facultatif: variables `JARVIS_VT_KEY` et `JARVIS_LLM_KEY` (23.4, 24.4), puis redémarrage du service;
6. nouvel instantané `labo-pret`: c'est lui que l'on restaure entre deux scénarios.

## 29.3 L'outil `EventInjector`

Pour reproduire des situations impossibles à créer proprement (connexion vers une adresse de documentation, insertion d'une clé USB), un petit programme injecte des événements dans le service.

- **Pilier A** ajoute, au Jour 4, `JArvIs.Service/Debug/DebugIpcHandler.cs`, **compilé seulement en Debug** (`#if DEBUG`), pour le message `InjectEvent` (administrateur):
- la charge est un `SecurityEvent` en JSON, publié tel quel dans `EventBus`;
- **Pilier C** écrit `tools/EventInjector` (`dotnet new console -n EventInjector -o` `tools/EventInjector`, puis `dotnet sln add`) avec deux commandes:

```text
dotnet run --project tools/EventInjector -- connection --pid 4242 --remote
203.0.113.50 --port 4444
dotnet run --project tools/EventInjector -- device --root C:\jarvis-lab\fake-
usb
```

`connection` publie un `ConnectionOpened` (`Source` `D03.Network`, `ImagePath` lu depuis le processus du `--pid` s'il existe). `device` publie un `DeviceArrived`.

## 29.4 Les scénarios

**S1: fichier de test EICAR (D01, D10).** Dans la VM, créer `C:\jarvis-lab\eicar.com` avec la chaîne officielle de eicar.org. Attendre 10 secondes au plus. Attendu: findings `D01-HASH-KNOWN-BAD` et `D01-RULE-EICAR`; un incident; **score 96** (calcul: deux findings Critical, de confiance 1,0 et 0,9, donnent 85 et 76,5 points, soit 100 × (1 − 0,15 × 0,235) = 96,475, arrondi à 96); mise en quarantaine **automatique**; le fichier a disparu du dossier et apparaît dans l'écran Quarantaine. Puis cliquer Restaurer: le fichier revient, SHA-256 identique, action journalisée. Réussite: tout ce qui précède, avec une détection en moins de 10 secondes.

**S2: application inconnue (D01, D02, D03, D09, corrélation, D10).** Pilier C écrit `tools/UnknownApp`, un programme console inoffensif qui, au lancement: ajoute la valeur `JarvisDemo` dans `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` pointant vers lui-même, lance `cmd.exe /c timeout /t 5`, puis attend 120 secondes. Préparation:

```text
Copy-Item UnknownApp.exe "$env:USERPROFILE\Downloads\setup-helper.exe"
Set-Content -Path "$env:USERPROFILE\Downloads\setup-helper.exe" -Stream
Zone.Identifier -Value "[ZoneTransfer]`r`nZoneId=3"
```

Lancer le programme, noter son numéro de processus, puis injecter: `EventInjector` `connection --pid <pid> --remote 203.0.113.50 --port 4444`. Attendu: **un seul incident** réunissant `D01-HEUR-FROM-INTERNET`, `D01-HEUR-RISKY-LOCATION`, `D01-HEUR-UNSIGNED`, `D02-PROC-RISKY-LOCATION`, `D02-RUN-KEY-ADDED` (gravité High, le programme est dans `Downloads`), `D03-CONN-RARE-PORT`, `D03-CONN-UNKNOWN-APP`, `D09-REP-BAD-IP`; **score d'au moins 85** (quatre modules: bonus de +30; la valeur exacte est relevée au Jour 5 et inscrite ici); actions automatiques: suspension du processus, blocage de `203.0.113.50`, mise en quarantaine du fichier; l'explication de D11 cite l'origine inconnue, la clé de démarrage et la connexion suspecte. Réussite: tout cela, et les trois actions s'annulent depuis l'interface.

**S3: ransomware simulé (D06, D10).** Lancer `RansomSim` (20.6) dans un dossier de `C:\jarvis-lab`, appuyer sur une touche. Attendu: alerte en moins de 10 secondes, `D06-MASS-MODIFY` à confiance 1,0, score 85, suspension automatique du processus, compteur de `RansomSim` figé. Réussite: le compteur s'arrête avant 150; **le nombre exact de fichiers touchés est mesuré au Jour 4 et annoncé tel que mesuré en soutenance**.

**S4: support USB (D07).** Créer `C:\jarvis-lab\fake-usb` avec un `autorun.inf`, un fichier texte nommé `photos.jpg.exe`, un raccourci `.lnk` et un dossier caché; exécuter `EventInjector device --root C:\jarvis-lab\fake-usb`. Attendu: `D07-AUTORUN`, `D07-DOUBLE-EXT`, `D07-LNK-HIDDEN-FOLDER`, `D07-UNKNOWN-DEVICE`; score de 40 à 69; **boîte de confirmation** (tranche « demander »). Réussite: refuser ne fait rien, autoriser met en quarantaine les fichiers dangereux.

**S5: e-mail piégé (D04).** Écran Outils, analyser `phishing-demo.eml` puis `legit-demo.eml`. Réussite: verdict `Dangereux` avec au moins `D04-LINK-MISMATCH`, `D04-ATTACH-DOUBLE-EXT`, `D04-URGENCY`; verdict `Rien d'anormal` pour l'autre.

**S6: liens (D05).** Écran Outils, vérifier `https://microsooft-login.example/verify`, `https://paypal-secure-login.example/, http://203.0.113.50/login,` `https://www.microsoft.com/fr-fr`. Réussite: les trois premiers sont `Dangereux` ou `Suspect` avec les règles du 19.4, le dernier `Rien d'anormal`.

**S7: audit (D08).** Désactiver le pare-feu dans la VM, lancer l'audit depuis l'écran Audit. Réussite: `D08-FIREWALL` en échec (High) avec sa recommandation; aucun incident n'est ouvert; réactiver le pare-feu et relancer: le contrôle passe.

**S8: assistant (D11).** Après S2, ouvrir l'incident et demander « Pourquoi avez-vous bloqué cette application?» **hors-ligne** puis **en ligne** (clé configurée). Réussite: réponse en français de 6 phrases au maximum, cohérente avec les findings, sans chemin complet; hors-ligne, la réponse arrive instantanément.

**S9: récupération de compte (D12).** Créer un compte local `jarvis-test`. Dans l'écran Récupération: s'enrôler (PIN, QR, codes). Vérification correcte: mot de passe temporaire affiché une fois, avertissement EFS affiché, ouverture de session avec changement obligatoire. Puis 3 vérifications fausses: verrouillé. Réussite: verrouillage effectif, aucun secret dans le journal. (Pour ne pas attendre 15 minutes, régler `lockoutMinutes` à 1 pour ce test.)

**S10: faux positif et mode Assistance (autonomie).** Passer en mode **Assistance** (Paramètres), rejouer S2. Attendu: aucune action automatique; boîte de confirmation; **Refuser**: aucune action, ligne `false_positive` dans `feedback`. Réussite: le fichier reste en place et le processus continue.

## 29.5 Mesures à relever (et à annoncer telles que mesurées)

- durée entre la création d'EICAR et la mise en quarantaine, 5 mesures, valeur médiane;
- processeur moyen et mémoire de `JArvIs.Service` au repos pendant 10 minutes (objectifs visés: moins de 5 % de processeur et moins de 300 Mo; ce sont des **objectifs**, pas des promesses);
- fichiers touchés par `RansomSim` avant la suspension;
- si le chapitre 14 est livré: `risk.metrics.json`.
