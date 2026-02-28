# Card Demo (Unity 6000.3.10f1)

## What It Is
This repository is a deterministic, content-driven card game demo inspired by Cultist-style tabletop loops. The project is set up to be demo-friendly and mod-friendly: gameplay data lives in JSON, runtime systems are deterministic, and content merges can be validated and diffed in batch.

## Key Features
- Deterministic tick order across systems.
- Seeded RNG for reproducible outcomes.
- Save/load continuity for long-running state.
- Content patch layer with `deleted:true` support.
- `ValidateContent` with patch diff log output.
- Deck gating based on world/table conditions.
- Greedy capture flow for card-slot resolution.
- Influence merge/decay progression behaviors.
- Season-gated recipes via existing requirement fields.
- Endings with grace-period handling.
- HUD speed and pause indicators.
- Tooltip details: sorted aspects, lifetime, stack info.

## Quick Start
1. Open the project in Unity `6000.3.10f1`.
2. Open scene: `Assets/Scenes/Main.unity`.
3. Press Play.

## Test Commands
From repo root:

```bash
./scripts/compile_check.sh

/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -logFile Logs/test_editmode.log \
  -runTests -testPlatform EditMode \
  -testResults Logs/editmode_results.xml \
  -projectPath "$(pwd)"

/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -logFile Logs/test_playmode.log \
  -runTests -testPlatform PlayMode \
  -testResults Logs/playmode_results.xml \
  -projectPath "$(pwd)"

/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -logFile Logs/validate_content.log \
  -projectPath "$(pwd)" \
  -executeMethod CultistTech.Editor.ContentToolsMenu.ValidateContent
```

## Modding Quickstart
1. Base content lives at `Assets/StreamingAssets/content/base/`.
2. Add mod packages under `Assets/StreamingAssets/content/mods/<your_mod>/`.
3. Add patch packages under `Assets/StreamingAssets/content/patches/<your_patch>/`.
4. Use the same entry ids to patch existing objects.
5. Use `"deleted": true` to remove an entry from final merged output.
6. Run `ValidateContent` in batch and check the `Content Patch Diff` block in logs.

## Project Structure
- `Assets/StreamingAssets/content/`: base/mod/patch JSON content.
- `Assets/Scripts/Runtime/Systems/`: simulation and game-loop systems.
- `Assets/Scripts/Runtime/UI/`: HUD, stations, overlays, card presentation.
- `Assets/Tests/EditMode/` and `Assets/Tests/PlayMode/`: test suites.
- `Assets/Scripts/Editor/`: validation and tooling entry points.
