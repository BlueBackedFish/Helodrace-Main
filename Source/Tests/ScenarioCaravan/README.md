# Helod Caravan scenario check

Run `Start-Checks.ps1 -RuntimeRoot <repo>/.codex-staging/ScenarioCaravan/<fresh-name>`, then collect it with `Source/Tests/Wait-Game17Host.ps1`. The check applies the `HD_Scenario_Caravan` parts to an actual 1.7 quicktest colony: LOW/HIGH neutral relations at 40/20, 30 financial goodwill each, the 1200 Sthaler LOW debt due in 60 days with no extra cash and LOW financial goodwill floored at 0, the starting research and items, the M16A1 TA11/30-round preset, each xenotype's fixed outfit over five generated pawns, and 40% mild nicotine dependence for Mexican and arctic Helods only over 200 pawns each, and that the Helod hoodie and baseball cap are tailored from a chosen fabric or leather and can be dyed.

The Helod player faction allows only cloth for starting apparel, so the Mexican caravan kind sets `ignoreFactionApparelStuffRequirements` for its steel helmet.

Run `run-190554`: 209 PASS and COMPLETE; only the existing missing Workshop folder and main-menu `UpdateNotice` errors, plus Helod name-pool exhaustion from generating about 840 test pawns in one session.
