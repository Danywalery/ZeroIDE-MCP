# Code signing policy

[По-русски](#по-русски)

**Status: applying.** ZeroIDE MCP is applying to the [SignPath Foundation](https://signpath.org/) program for open source projects. Until the application is approved, release files are **not code-signed** and Windows SmartScreen may warn when you start them. Their origin can already be checked: see [Verify a download](#verify-a-download).

Once approved: Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## What is signed

- `ZeroIDE-MCP-Setup.exe`, the installer published on [GitHub Releases](https://github.com/Danywalery/ZeroIDE-MCP/releases).
- `ZeroIDE-MCP.exe`, the tray app inside `zeroide-mcp.zip` and inside the installer.

Nothing else is signed with the project's certificate. Upstream open source components keep their own publishers' signatures (or none) and are never signed as ZeroIDE files: the Node.js packages in `server/node_modules`, and what is downloaded only when you choose it (portable Node.js from nodejs.org, ngrok, cloudflared, Tailscale).

## How a release is built and signed

- The only official source is https://github.com/Danywalery/ZeroIDE-MCP.
- Release files are built only by the public workflow [`.github/workflows/release.yml`](.github/workflows/release.yml) on GitHub-hosted runners, from the tagged commit. It runs the tests, builds the tray app, stages the package, builds the installer and publishes both files with their SHA-256. Files built on a developer's PC are never signed or published.
- Every signing request is approved by hand by an approver (see below).
- The private key is kept by SignPath in a hardware security module. The project never holds it.
- From 0.7.0 on, every release file also has a signed GitHub build attestation (Sigstore) that ties it to this repository, the workflow and the commit.

## Team roles

ZeroIDE MCP has one maintainer, who holds all roles.

- Committers and reviewers: [Danywalery](https://github.com/Danywalery). Pull requests from other people are reviewed by the maintainer before they are merged.
- Approvers: [Danywalery](https://github.com/Danywalery). No release is signed without the approver's explicit approval of its signing request.

Everyone in these roles uses multi-factor authentication for GitHub and for SignPath.

## Privacy policy

See [PRIVACY.md](PRIVACY.md). In short: ZeroIDE MCP never sends your files, commands, prompts, results or tokens to the project. It uses the network for the connections you set up yourself, for the update check (can be switched off) and for anonymous usage statistics (asked in the setup wizard, can be switched off; details in [docs/USAGE_STATS.md](docs/USAGE_STATS.md)).

## Verify a download

```powershell
# compare with ZeroIDE-MCP-Setup.exe.sha256 from the same release
Get-FileHash .\ZeroIDE-MCP-Setup.exe -Algorithm SHA256
# releases from 0.7.0 on: built by this repository's GitHub Actions from the published source
gh attestation verify .\ZeroIDE-MCP-Setup.exe --repo Danywalery/ZeroIDE-MCP
```

When releases are signed: right-click the file, **Properties → Digital Signatures**, the signer is **SignPath Foundation**.

## Reporting

Security issues: [SECURITY.md](SECURITY.md). If you believe a file signed for this project breaks this policy, please also write to support@signpath.io.

## По-русски

**Статус: заявка подаётся.** ZeroIDE MCP подаёт заявку в программу [SignPath Foundation](https://signpath.org/) для проектов с открытым кодом. Пока заявку не одобрили, файлы релиза **не подписаны**, и Windows SmartScreen может предупредить при запуске. Происхождение файла можно проверить уже сейчас, см. [Verify a download](#verify-a-download).

После одобрения: Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

- **Что подписывается:** `ZeroIDE-MCP-Setup.exe` и `ZeroIDE-MCP.exe` (внутри `zeroide-mcp.zip` и установщика). Чужие компоненты (пакеты Node.js, Node.js, ngrok, cloudflared, Tailscale) сертификатом проекта не подписываются.
- **Как:** только публичный workflow `.github/workflows/release.yml` на машинах GitHub из коммита релиза; каждый запрос на подпись одобряется вручную; закрытый ключ хранится у SignPath в HSM, у проекта его нет.
- **Роли:** автор, ревьюер и подтверждающий: [Danywalery](https://github.com/Danywalery). Двухфакторная защита включена в GitHub и SignPath.
- **Конфиденциальность:** [PRIVACY.md](PRIVACY.md).
