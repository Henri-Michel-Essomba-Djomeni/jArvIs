# 30. Soutenance

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

## 30.1 Message en trois temps

1. **Vision**: un agent qui comprend avant d'agir, pas un antivirus de plus;
2. **Preuve**: une démonstration qui marche, sur des scénarios que l'on maîtrise;
3. **Honnêteté**: ce qui est complet, ce qui est réduit, ce qui manque. Cette franchise est une force: le prof cherche des étudiants qui savent juger leur propre travail.

## 30.2 Trame (base 20 minutes, à adapter à la durée donnée)

| Minutes | Contenu | Qui |
| --- | --- | --- |
| 0 à 3 | problème et vision | Essomba |
| 3 à 6 | architecture, trajet d'un événement, score et autonomie contrôlée | Essomba et Raïssa |
| 6 à 9 | démonstration S1 (EICAR, quarantaine, restauration) | Valdez |
| 9 à 13 | démonstrations S2 (application inconnue) et S3 (ransomware) | Hugo |
| 13 à 15 | démonstration S8 (l'assistant explique) | Raïssa |
| 15 à 18 | S5, S6, S7 (e-mail, lien, audit) puis S9 (récupération sans contournement) | Belviane |
| 18 à 20 | profondeurs et limites (27.2), évolutions, conclusion | Essomba |

## 30.3 Préparation (veille de la soutenance)

- instantané `labo-pret` restauré; chaque scénario rejoué **deux fois**;
- **vidéo de secours** de chaque scénario (enregistrement d'écran);
- copie exportée de la VM sur un second support;
- le mode hors-ligne de D11 testé **sans Internet**;
- ordinateur de présentation essayé avec le projecteur, batterie et chargeur;
- diapositives (10): titre, problème, vision, architecture, score et autonomie, démonstration, tableau des profondeurs (honnêteté), limites, équipe et répartition, évolutions et conclusion.

## 30.4 Questions probables

| Question | Axe de réponse |
| --- | --- |
| Pourquoi pas simplement Microsoft Defender? | Nous ne prétendons pas le remplacer. Il utilise déjà l'apprentissage et l'analyse de comportement. Notre apport est un agent qui corrèle, explique, agit avec des garde-fous et reste auditable, et notre projet montre cette architecture. |
| Pourquoi pas de pilote noyau? | Risque (un pilote défaillant fait planter Windows), durée, signature obligatoire. C'est une limite assumée (27.2). |
| Comment évitez-vous les faux positifs? | Règles de confiance, cibles protégées, tranche « demander confirmation », explication, boucle de retour (S10). |
| Et si l'IA se trompe? | L'IA n'agit jamais: règles déterministes pour décider, modèle de langage pour expliquer (texte seul), modèle statistique borné à plus ou moins 15 points. |
| Votre agent peut-il être attaqué? | Oui, comme tout programme. Service sous SYSTEM, tube nommé avec droits explicites, messages sensibles réservés aux administrateurs, aucune commande assemblée en texte. Nous n'affirmons pas qu'il est inviolable. |
| Pourquoi D12 ne déverrouille-t-il pas une machine verrouillée? | Parce que c'est exactement ce que ferait un attaquant. D12 guide l'utilisateur légitime avec deux facteurs, un administrateur connecté et une journalisation complète. |
| Que sortez-vous de la machine? | Seulement des empreintes SHA-256 et des adresses IP publiques vers le service de réputation, et du texte sans chemin complet vers le modèle de langage. Les deux sont facultatifs. |
| Avec trois mois de plus? | IPv6, fusion d'incidents, vraie liste des suffixes publics, journal à chaîne d'empreintes, modèle entraîné sur de vraies données, extension aux autres systèmes (l'architecture le permet). |
