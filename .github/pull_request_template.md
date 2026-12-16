## Summary
- Closes #

## Size & Scope Check
- [ ] Single focused issue/slice (~200–400 lines changed)
- [ ] Does not touch `IDatabaseProvider`, security/credentials, CI workflows, or `Directory.Packages.props` (or labeled `needs-human-review`)

## Verification Output
- [ ] `dotnet format SharpGrid.sln --verify-no-changes`
- [ ] `dotnet build SharpGrid.sln -c Release`
- [ ] `dotnet test SharpGrid.sln -c Release`
- [ ] `dotnet publish src/SharpGrid.Cli/SharpGrid.Cli.csproj -c Release -r linux-x64 -p:PublishAot=true`
- [ ] `./src/SharpGrid.Cli/bin/Release/net10.0/linux-x64/publish/SharpGrid.Cli --smoke-test`

<details>
<summary>Paste command output summary</summary>

```text
```

</details>
