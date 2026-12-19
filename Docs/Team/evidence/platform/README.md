# Platform & Release evidence

Local runs only: nothing was published, uploaded or started on a server. Outputs of each run stay under `%TEMP%\drn-platform\`.

| Evidence | Script | What it shows |
|---|---|---|
| [package-dryrun.md](package-dryrun.md) | `Tools/Release/Invoke-PackageDryRun.ps1 -Evidence` | Public game package and example addon packages as laid out from HEAD; client artifact free of server code; the client archive rebuilds alone on a clean compiler |
| [bundle-check.md](bundle-check.md) | `Tools/Release/Test-DedicatedBundle.ps1` | The operator bundle staged from HEAD and every bundle check |
