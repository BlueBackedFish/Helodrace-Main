# Helod Caravan scenario check

Run `Start-Checks.ps1 -RuntimeRoot <repo>/.codex-staging/ScenarioCaravan/<fresh-name>`, then collect it with `Source/Tests/Wait-Game17Host.ps1`. The check applies the `HD_Scenario_Caravan` parts to an actual 1.7 quicktest colony: LOW/HIGH neutral relations at 40/20, 30 financial goodwill each, the 1200 Sthaler LOW loan due in 60 days with LOW financial goodwill floored at 0, the starting items and the M16A1 TA11/30-round preset.

Run `run-175525`: 17 PASS and COMPLETE; only the existing missing Workshop folder and main-menu `UpdateNotice` errors.
