# Contributing

Thanks for taking the time to help. This is a small, opinionated project, so a
short conversation before a large change saves work for everyone.

## Before you start

- Open an issue describing the problem or proposal.
- For anything larger than a bug fix, wait for a reply before writing code.

## Ground rules

The launcher's value is that it does not overstate what it knows. Changes that
weaken these boundaries will not be merged:

- No item injection, inventory edits, or memory manipulation.
- No DRM or protection circumvention.
- No invented peers, lobbies, or connection states.
- No password, token, or save content in logs, diagnostics, or tests.
- No writes outside the launcher's own data folders and the selected mod
  folder.

## Development

Requirements: Windows 10/11 and the .NET 8 SDK.

```powershell
dotnet build SekiroCoopHub.sln -c Release
dotnet test tests/SekiroCoopHub.Tests/SekiroCoopHub.Tests.csproj
```

Guidelines:

- Keep Core and ViewModels free of WPF types; platform code belongs in
  Presentation.
- All I/O is asynchronous and cancellable.
- New behaviour needs a test. Bug fixes should include a regression test.
- Match the surrounding naming, file layout, and comment style.
- Do not reformat unrelated code in the same pull request.

## Pull requests

- One topic per pull request, with a short description of the problem and the
  approach.
- State what you verified and what you could not verify.
- Keep the build at zero warnings.

By contributing you agree that your contribution is licensed under the MIT
License in [LICENSE](LICENSE).
