# CI and release

The workflows need access to a Linux RimWorld 1.7 image at
`ghcr.io/<repository owner>/rimworld-game:latest` (or a versioned tag). Grant
the repository's Actions token read access to that package. The image must
contain the complete game under `/game`, including its executable and game
assemblies. The workflows download Harmony (Workshop item 2009463077) through
anonymous SteamCMD; no other Workshop mods are required.

Pushes and pull requests build and run the DevTools tests against the packaged
mod. Test results are uploaded as artifacts; the check report is skipped for
fork pull requests and Dependabot runs because their tokens are read-only.
A `v*` tag runs the same checks before publishing that package to GitHub
and Workshop. Manual release runs test only and do not deploy. The `Steam`
environment needs `STEAM_USERNAME` and `STEAM_CONFIG_VDF` secrets and any
required deployment approval. The Workshop item ID is read from
`About/PublishedFileId.txt`.
