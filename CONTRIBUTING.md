# Contribuer à SnesCS

## Signaler un problème ou proposer une idée

Ouvre un ticket dans l’onglet **Issues** après avoir cherché un sujet similaire. Pour un bogue, indique la version du SDK, la version de .NET, le plus petit exemple qui reproduit le problème, le résultat obtenu et celui attendu. Si le comportement dépend de la console, précise la région, la cartouche et le matériel ou l’émulateur utilisé.

Pour une nouvelle fonctionnalité, montre le code que tu aimerais pouvoir écrire ou le cas matériel qui manque.

## Proposer du code ou de la documentation

1. Clique sur **Fork** pour créer ta copie du dépôt. Clone cette copie sur ton PC.
2. Crée une branche depuis la branche de développement avec `git switch -c ma-modification origin/dev`.
3. Fais ta modification. Pour un changement du compilateur ou du SDK, compile le jeu de démonstration et le paquet avec les commandes du [guide de développement](docs/DEVELOPMENT.md). Si tu as Mesen 2, lance aussi `.\Scripts\Run.cmd suite`.
4. Enregistre ton changement avec Git, pousse ta branche sur ton fork, puis ouvre une pull request vers `dev`. Décris le problème résolu et les essais effectués. Une correction de documentation peut aussi être proposée directement avec le bouton crayon sur GitHub.

Animapix examine les propositions et décide de leur intégration dans la branche `dev`. Les versions de production sont intégrées à `main`. Les échanges en français et en anglais sont les bienvenus.

Les contributions au code Animapix sont accueillies sous MPL 2.0. Si tu as déjà un correctif, tu peux ouvrir directement une pull request, même pour une seule ligne.
