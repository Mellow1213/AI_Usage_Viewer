# Project boundary

This repository is AI Usage Viewer only. Build with build-widget.ps1 and run Release\AIUsageWidget.exe. OpenClaw Dashboard is the separate repository at D:\Projects\OpenClaw_Dashboard, running Release\OpenClawViewer.exe. Do not apply Dashboard icon or WebView changes to AI Usage Viewer.

Keep the existing AI Usage triangle icon, animations, account storage at %LOCALAPPDATA%\AIUsageWidget, and unrelated in-progress changes when working on this project.

# Development and daily-use environments

For normal development, run `build-dev-widget.ps1` (which calls `build-widget.ps1`) and `run-dev-widget.cmd`. Development binaries live in `artifacts/dev-build`; account settings, WebView state, history and logs live in `artifacts/dev-profile`. Never copy real account data into that profile. Keep legacy `Release/` output and the running daily-use app intact.

Daily use runs the installed application from the Windows Start menu, outside the coding tool's package environment, using the normal `%LOCALAPPDATA%\AIUsageWidget` profile. `run-widget.cmd` is installation-only and must not fall back to development binaries. A packaged parent's AppData redirection can select a different profile even when the visible path is identical; do not launch the daily-use app directly from the coding tool or point it at a `Packages/.../LocalCache` profile. Local account migration must preserve backups and must not stop, update or restart the existing app automatically.

# Provider usage conditions

Before implementing, changing, verifying or releasing a usage integration, review the provider's current official terms and documentation for the intended interface, account type and data access. Keep automated checks on isolated fixtures. When the user explicitly requests a live quota check, use the official read-only command with the CLI's existing login and report only the requested quota fields.

For Antigravity, use the unmodified official CLI's `agy usage --json` and the current user's own CLI login. Keep authentication inside the official CLI and keep live quota output out of test fixtures, preview files and repository logs. Review any applicable organization terms for managed accounts. [CLI reference](https://antigravity.google/docs/cli/reference/) · [Antigravity terms](https://antigravity.google/terms/)

# User approval before delivery

Prepare application changes, isolated local builds, checks and a concrete preview for review first. Remote pushes, updates to origin/main and public releases require the user's explicit approval of the prepared result. A request to implement a feature is not approval to deploy it. Without that approval, stop after local verification and report that the change is awaiting review. Never reuse or replace the already published 1.2.6 tag or assets.

# Supported build target

Build, CI and releases target Windows x64 only. Do not restore macOS build jobs, local bundle scripts or Mac release assets unless the user explicitly requests Mac support again. MacUsageWidget is retained as historical source and is outside the active build/release pipeline.

# Release workflow after user approval

The production update channel is the public GitHub Releases repository https://github.com/Mellow1213/AI_Usage_Viewer. Read docs/releasing.md before any application change. After the user explicitly approves delivery, follow that guide's release pipeline whenever application behavior, UI, or distributed files change; a local build, local feed, Git commit/push, or draft release alone is not completed production delivery. Documentation-only changes do not need a new app version.

1. Preserve unrelated changes and the user's running installed app. Build with build-widget.ps1 and run the relevant checks documented in UsageWidget/README.md. Use isolated test profiles, never real account data.
2. Increase UsageWidget/UsageWidget.csproj Version above the latest public release. Add docs/releases/<version>.md and update affected guides. Never reuse or replace a published version or tag.
3. Commit the intended source, tests, scripts and docs and push a codex/ branch or PR. Require Desktop verification CI to pass on that exact commit (Windows x64 build, portable checks and UI unit tests), then put the same commit on origin/main. Do not silently include unrelated in-progress work or generated Release/ binaries. If unrelated uncommitted source prevents release, report the specific blocker; do not discard it or bypass release checks.
4. Run ./publish-widget.ps1 -Version <version>. It requires successful CI for the same source commit, builds an isolated Windows x64 package, uploads installer/portable/full package/feed/checksums to a draft, verifies sizes and SHA256 digests, then publishes stable versions as Latest. User-requested beta versions use <next-version>-beta.<number>, publish as a public prerelease, and must preserve the stable Latest release. -ResumeDraft is only for resuming the exact same version and source commit after an interrupted upload.
5. Run ./verify-widget-release.ps1 -Version <version>. It checks and downloads through the production GitHub provider anonymously and verifies the real package without modifying the installed app/accounts. Report the version, release URL and verification result. Do not claim completion if upload, public visibility or the anonymous check fails.

The app checks once after startup and on the user's update-check button only. Download and restart/apply require the user's app buttons. Do not add periodic polling or silently restart/update the running production app. New PCs install Mellow.AIUsageViewer-win-Setup.exe once from Releases. Existing 1.1.0 local-feed installations can switch using use-github-updates.ps1 followed by one normal restart. publish-widget-local.ps1 is explicitly for local tests and does not fulfill production delivery.
