# Building tools

Every approved tool is on for every job. To switch one off, or keep it to some jobs, put `darkrp/building-tools.json` in the server's data folder ([example](building-tools.example.json)):

```json
{
  "Tools": {
    "SignTool": { "BlockedJobs": ["drn.citizen"] },
    "SurfaceTool": { "Enabled": false }
  },
  "SignsPerPlayer": 10,
  "SignLineLength": 64
}
```

| Setting | Meaning |
| --- | --- |
| `Tools.<tool>.Enabled` | `false` switches the tool off for everyone. |
| `Tools.<tool>.OnlyJobs` | Only these job IDs may use it. |
| `Tools.<tool>.BlockedJobs` | These job IDs may not. Wins over `OnlyJobs`. |
| `SignsPerPlayer` | Signs one player may have at once, 1 to 200 (default 10). |
| `SignLineLength` | Characters in one line of a sign, 1 to 128 (default 64). A sign has at most 8 lines. |

- Tool names: `BuilderTool`, `RemoverTool`, `ColourTool`, `MaterialTool`, `NoCollideTool`, `AlignTool`, `StackTool`, `BlueprintTool`, `SignTool`, `SurfaceTool`, `CircuitWireTool`, `CircuitDoorTool`, `CircuitGateTool`, `CircuitChipTool`, `CircuitSpawnTool`.
- Read when the server starts and on `rp_settings_reload`. A mistake is reported in the server log; a tool with a mistake in its own entry stays off until it is corrected.
- The host checks every selection, use and paste. A closed tool is greyed out in the Q menu, also right after a job change. What players already placed stays.

## Sign and Surface

- Both work only on things players built: your own, or where you were given rights. Never on the map, doors or city property, for staff too.
- A sign counts towards `MaxProps`, the building burst limit and `PropSpawnCost`, and leaves with its owner. Its text goes into the staff activity log (Building) when it is placed, edited or pasted.
- Signs show no text from web addresses.
- Surface takes only materials the Material tool allows, keeps a prop at least half opaque, and never changes its physics.
