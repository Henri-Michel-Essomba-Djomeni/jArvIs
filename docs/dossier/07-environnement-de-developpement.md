# 7. Environnement de développement

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

## 7.1 Poste de chaque membre

- Windows 10 ou 11, 64 bits;
- **SDK.NET 10**: vérifier avec `dotnet --list-sdks` qu'une ligne commence par `10.`;
- Un IDE: Visual Studio récent compatible.NET 10 (charge de travail « Développement .NET Desktop »), ou JetBrains Rider;
- Git installé, nom et e-mail configurés (`git config --global user.name` et `user.email`);
- Un client SQLite pour inspecter la base (DB Browser for SQLite).

## 7.2 Machine virtuelle de test (obligatoire)

Tout test d'exécution de l'agent avec des droits élevés, de quarantaine, de blocage réseau et de simulation de ransomware se fait dans une VM Windows (Hyper-V ou VirtualBox).

1. Créer la VM, installer Windows, installer le SDK.NET 10;
2. **Prendre un instantané** nommé `propre-depart`;
3. Après chaque série de tests risqués, restaurer l'instantané;
4. Ne jamais lier de dossier personnel de la machine réelle à la VM.

## 7.3 Fichier de test EICAR

EICAR est une chaîne de texte standard, inoffensive, que tous les antivirus reconnaissent comme « virus de test ». Elle sera placée dans `samples/` dans une version **neutralisée** (fichier `.txt` commenté) et générée dynamiquement dans la VM au moment des tests, pour ne pas déclencher l'antivirus de nos propres machines pendant le développement. Le détail est dans la fiche D01.

## 7.4 Création initiale de la solution (Pilier A uniquement, une seule fois)

Dans un dossier vide `jarvis-agent`, sur la branche `chore/initialisation-solution`:

```text
git init
git checkout -b chore/initialisation-solution
dotnet new sln -n JArvIs
dotnet new classlib -n JArvIs.Core -o src/JArvIs.Core
dotnet new classlib -n JArvIs.Sensors -o src/JArvIs.Sensors
dotnet new classlib -n JArvIs.Detection -o src/JArvIs.Detection
dotnet new classlib -n JArvIs.Intelligence -o src/JArvIs.Intelligence
dotnet new classlib -n JArvIs.Decision -o src/JArvIs.Decision
dotnet new classlib -n JArvIs.Response -o src/JArvIs.Response
dotnet new classlib -n JArvIs.Learning -o src/JArvIs.Learning
dotnet new worker -n JArvIs.Service -o src/JArvIs.Service
dotnet new wpf -n JArvIs.UI -o src/JArvIs.UI
dotnet new xunit -n JArvIs.Tests -o tests/JArvIs.Tests
```

Puis ajouter chaque projet à la solution avec `dotnet sln add <chemin du.csproj>`, une commande par projet. Selon la version du SDK, le fichier de solution créé est `JArvIs.sln` ou `JArvIs.slnx`: les deux conviennent, mais **toute l'équipe utilise le même**.

Références entre projets (sens unique, jamais circulaire): tous les projets référencent `JArvIs.Core`; `Service` référence `Sensors`, `Detection`, `Intelligence`, `Decision`, `Response`, `Learning`; `UI` référence uniquement `Core`; `Tests` référence tous les projets. Commande type: `dotnet add src/JArvIs.Sensors reference` `src/JArvIs.Core`.

Vérification: `dotnet build` doit se terminer sans erreur. Ensuite: créer le dépôt distant, pousser `main`, créer `develop`, protéger `main` (fusion uniquement par pull request), puis annoncer à l'équipe que les branches peuvent être créées.

Fin de la Partie 1.

Cette partie se réalise en premier: tout le reste s'appuie dessus.
