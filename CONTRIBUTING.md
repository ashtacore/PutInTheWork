# Contributing to Put In The Work

## Reporting a bug

Search existing issues first. Include the RimWorld build, mod version or commit, active expansions, mod load order and steps to reproduce on a test colony. Describe what happened and what you expected. For work assignments include the affected work giver, pawn settings and any FSF Complex Jobs options. Remove personal paths, account names and private details from screenshots and log excerpts.

## Proposing changes

Open an issue before starting a major feature. Describe the colony situation, how vanilla behaves and how a player would know the change helped. Check current game definitions when making claims about RimWorld mechanics.

## Developing locally

1. Fork the repository, clone your fork and create a focused branch from main.
2. Follow the [build and test instructions](README.md#build-and-test). Use your own installation of RimWorld 1.7 and Harmony 3.
3. Keep changes focused and add regression checks for changed behavior. Preserve player orders, work settings and save compatibility.
4. Run the Release build and test console. For game-facing changes, use a separate test colony and check vanilla work categories with Harmony, then add FSF Complex Jobs and RimHUD. Report any combinations you could not test.
5. Open a pull request explaining the change, linked issues, test results and known limitations. Include screenshots for interface changes.

Keep game files, third-party mod files, generated assemblies, saves and logs out of commits. Contributions are provided under the [MIT license](LICENSE). Only submit work you have permission to share.
