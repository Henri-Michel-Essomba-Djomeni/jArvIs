# 28. Plan jour par jour

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

Le **Jour 1** est le jour du démarrage. Les jalons priment sur les détails: si un jalon est menacé, on réduit le périmètre des profondeurs 2 et 3, jamais celui de la profondeur 1.

| Jour | Pilier A (Essomba) | Pilier B (Valdez) | Pilier C (Hugo) | Pilier D (Raïssa) | Pilier E (Belviane) |
| --- | --- | --- | --- | --- | --- |
| 1 | solution et dépôt (7.4); core-contrats avant midi; journal SQLite; squelette du service | risques R1 (YARA) et R4 (signature); début d01-hash-scanner | risque R2 (ETW) | lecture du dossier; après midi: début intel-correlation | ui-shell-wpf (manifeste, IpcClient); écriture des deux e-mails d'exemple |
| 2 | decision-score-risque; workers du service complets; IpcServer | D01: hash, moteur-regles, EICAR | D02: capteur de processus et premières règles | corrélateur terminé | interface: fenêtre principale, GetStatus |
| 3 | D10: quarantaine, blocage, retour arrière | D01: heuristiques-pe | D02 fichiers et registre; D03; D06 détecteur | D11 hors-ligne | D04; écran Incidents |
| 4 | D10 terminé; CoreIpcHandler; intégration | D08; D09 | D06 attribution et simulateur; D07 | D11 en ligne | D05; écrans Quarantaine, Outils, Tableau de bord |
| 5 | intégration, corrections | tests et corrections D01, D08, D09 | tests et corrections D02, D03, D06, D07 | D11 terminé | D12; écrans Audit, Assistant, Récupération, Paramètres |
| 6 | gel des fonctionnalités; scénarios S1 à S10; corrections | scénarios; corrections | scénarios; corrections | scénarios; chapitre 14 (optionnel) | scénarios; corrections interface |
| 7 | répétitions de soutenance, vidéo de secours, remise |   |   |   |   |

## 28.1 Jalons

1. **Fin du Jour 2**: scénario S1 de bout en bout **en console** (EICAR détecté, incident, score 96, quarantaine automatique);
2. **Fin du Jour 4**: les 12 modules existent dans leur version minimale;
3. **Fin du Jour 5**: interface complète branchée sur le service réel;
4. **Début du Jour 6**: gel: plus aucune branche `feature/` nouvelle, seulement des `fix/`;
5. **Fin du Jour 6**: S1 à S10 passent **deux fois de suite** sur un instantané propre.

## 28.2 Rituels

- Point de 15 minutes chaque matin, à heure fixe: ce qui est fini, ce qui bloque;
- intégration chaque soir par le Pilier A: `develop` vers `main` seulement si `dotnet` `build` et `dotnet test` passent (6.4);
- bloqué plus de 30 minutes: issue `[BLOCAGE]` et demande d'aide;
- **binômes de secours** si un membre est indisponible: A reprend D (et inversement), B et C se remplacent, E est secouru par D.

## 28.3 Ordre de sacrifice si le temps manque

On abandonne dans cet ordre: chapitre 14 (apprentissage), puis D05, D04, D07 réduits à leur noyau, puis la partie en ligne de D11 et de D09. **Jamais**: D01, D02, D03, D06, D10, la corrélation, le moteur de décision et l'interface.

## 28.4 Registre des risques

| Id | Risque | Échéance | Repli |
| --- | --- | --- | --- |
| R1 | liaison YARA en C# | Jour 1 | moteur de règles maison (15.5) |
| R2 | événements ETW | Jour 1 | WMI (16.4) |
| R3 | modèle de langage indisponible | Jour 5 | explications hors-ligne (24.3) |
| R4 | WinVerifyTrust mal appelé | Jour 1 | retirer D01-TRUST-MS-SIGNED (le score monte légèrement, le reste fonctionne) |
| R5 | retard général | Jour 4 | ordre de sacrifice (28.3) |
| R6 | Defender supprime EICAR | Jour 1 | exclusion du dossier de laboratoire dans la VM (15.8) |
| R7 | confusion SYSTEM contre utilisateur (profils, registre) | Jour 2 | relire 16.2 |
| R8 | machine virtuelle corrompue | permanent | instantané propre-depart et export de la VM |
| R9 | quota du service de réputation | Jour 4 | listes locales et cache (23.4) |
