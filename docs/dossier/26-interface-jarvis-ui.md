# 26. Interface: JArvIs.UI

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

> Partie 4: Livraison

**Pilier E.** Branches: `feature/ui-shell-wpf` (Jours 1 et 2), `feature/ui-tableau-bord` (Jours 3 à 5).

## 26.1 Principes

- **L'interface ne contient aucune logique de sécurité.** Elle affiche ce que dit le service et envoie les demandes de l'utilisateur par le tube nommé (9.4). Elle ne référence que `JArvIs.Core`.
- Elle se lance **en tant qu'administrateur** (sinon les messages réservés des chapitres 9 et 25 sont refusés). Dans le projet: ajouter un fichier `app.manifest` avec `<requestedExecutionLevel level="requireAdministrator" uiAccess="false"` />.
- Bibliothèque unique en plus du cadre WPF: `dotnet add src/JArvIs.UI package` `CommunityToolkit.Mvvm` (motif MVVM: une vue, un ViewModel).
- Tous les textes sont en français; les couleurs suivent les tranches du score: vert de 0 à 39, orange de 40 à 69, rouge de 70 à 100.
- Les mises à jour d'un même incident ne redessinent l'écran **qu'une fois par seconde** au maximum (le service peut envoyer des mises à jour rapprochées, 13.3).

## 26.2 Structure

```text
JArvIs.UI/
├─ App.xaml, App.xaml.cs, app.manifest
├─ Services/IpcClient.cs
├─ Services/NotificationCenter.cs      notifications Windows et boîte de
confirmation
├─ ViewModels/                         Shell, Dashboard, Incidents,
IncidentDetail,
│                                      Quarantine, Audit, Tools, Assistant,
Recovery, Settings
├─ Views/                              un UserControl par écran
└─ Resources/Theme.xaml, Icons.xaml
```

## 26.3 Client du tube nommé (`IpcClient`)

- Connexion: `new NamedPipeClientStream(".", "jarvis-ipc",` `PipeDirection.InOut, PipeOptions.Asynchronous)`, lecture et écriture en JSON Lines UTF-8 (une ligne par message, 9.4).

```text
Task<JsonElement> RequestAsync(string type, object? payload,
```

- `CancellationToken ct)`: crée un `Guid` d'identifiant, écrit l'enveloppe `{ "type",` `"id", "payload" }`, attend la réponse qui porte le même `id` (un dictionnaire de `TaskCompletionSource`). Délai maximal: 15 secondes.
- Les messages **sans `id`** sont des notifications: l'événement `NotificationReceived(type, payload)` les transmet aux ViewModels.
- Perte de connexion: nouvelles tentatives après 1, 2, 5 puis 10 secondes (toutes les 10 secondes ensuite); la barre d'état affiche « Service injoignable » et **toutes les actions sont désactivées** tant que la connexion est coupée.

## 26.4 Les écrans

| Écran | Messages utilisés | Contenu |
| --- | --- | --- |
| Tableau de bord | GetStatus, GetIncidents | état global (Protégé, Attention, Menace), jauge du score du dernier incident, compteurs, 5 derniers incidents, état des 12 modules |
| Incidents | GetIncidents, GetIncidentReport, AskAssistant, UserDecision | liste filtrable; détail: findings, chronologie, actions faites, explication du 24.3, boutons Autoriser, Refuser, et Arrêter le processus (demande confirmée) |
| Quarantaine | GetQuarantine, RestoreQuarantine | fichiers isolés, bouton Restaurer |
| Audit | RunAudit | les 12 contrôles avec leur état et leurs recommandations |
| Outils | ScanPath, CheckUrl, AnalyzeEmail | analyser un fichier, un lien, un message.eml; surveillance du presse-papiers (case à cocher, désactivée par défaut) |
| Assistant | AskAssistant | conversation; mention « Modèle en ligne disponible » ou « Mode hors-ligne » |
| Récupération | RecoveryEnroll, RecoveryVerify | enrôlement (QR et codes de secours), vérification, procédures officielles, avertissement EFS |
| Paramètres | GetModules, SetModule, SetAutonomy, GetJournal | interrupteur par module, mode Assistance (allowAutoActions faux) ou Autonomie contrôlée (par défaut), journal |

**Boîte de confirmation.** À chaque `ConfirmationRequired`, la fenêtre affiche l'explication (D11), la liste des actions proposées, le score; elle propose Autoriser ou Refuser et envoie `UserDecision`. Fermer la fenêtre ne vaut pas accord.

## 26.5 Icônes et thème

Les icônes sont des `Geometry` XAML dans `Resources/Icons.xaml`, dessinées en SVG par Claude à la demande du Pilier E (le chemin `d` du SVG s'utilise tel quel dans `Path.Data`), jamais récupérées sur Internet. Icônes à produire: tableau de bord, bouclier validé, alerte, incident, quarantaine, audit, assistant, clé, engrenage, USB, réseau, courrier, lien, analyse de fichier, pause, lecture. Palette (`Theme.xaml`): fond `#0F1720`, surface `#17212B`, texte `#E6EDF3`, accent `#4CC9F0`, bon `#2EC27E`, attention `#F5A524`, danger `#E5484D`.

## 26.6 Étapes

1. Jours 1 et 2: `app.manifest`, `IpcClient`, fenêtre principale avec navigation et barre d'état affichant la réponse de `GetStatus`; écrans vides.
2. Jour 3: écran Incidents (liste, détail, boîte de confirmation).
3. Jour 4: Quarantaine, Outils, Tableau de bord.
4. Jour 5: Audit, Assistant, Récupération, Paramètres.

## 26.7 Tests et « Terminé »

- `IpcClient` testé contre un faux serveur (`NamedPipeServerStream` créé dans le test)
- : réponse corrélée par `id`, notification sans `id`, délai dépassé, reconnexion après coupure;
- ViewModels testés sans fenêtre (les messages sont simulés);
- liste de contrôle manuelle: chaque écran affiche un état « chargement », un état «erreur » et un état « vide »;
- **Terminé** quand les 8 écrans fonctionnent contre le service réel, que S1 se déroule entièrement depuis l'interface et que l'arrêt du service est signalé en moins de 15 secondes.
