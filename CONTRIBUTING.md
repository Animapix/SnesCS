# Contributing to SnesCS

## Report a problem or suggest an idea

Open an issue in the **Issues** tab after searching for a similar topic. For a bug, give the SDK version, the .NET version, the smallest example that reproduces the problem, the result you got and the one you expected. If the behavior depends on the console, give the region, the cartridge and the hardware or emulator used.

For a new feature, show the code you would like to write or the hardware case that is missing.

## Propose code or documentation

1. Click **Fork** to create your copy of the repository. Clone this copy on your computer.
2. Create a branch from the development branch with `git switch -c my-change origin/dev`.
3. Make your change. For a change to the compiler or the SDK, build the demo game and the package with the commands of the [development guide](docs/DEVELOPMENT.md). If you have Mesen 2, also run `.\Scripts\Run.cmd suite`.
4. Commit your change with Git, push your branch to your fork, then open a pull request to `dev`. Describe the problem solved and the tests you ran. A documentation fix can also be proposed directly with the pencil button on GitHub.

Animapix reviews the proposals and decides whether to merge them into the `dev` branch. Production releases are merged into `main`. Discussions in English and French are welcome.

Contributions to the Animapix code are accepted under the MPL 2.0. If you already have a fix, you can open a pull request directly, even for a single line.
