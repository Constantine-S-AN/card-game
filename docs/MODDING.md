# Modding and Patch Layer Notes

## Content Discovery Order
Merged content is resolved in deterministic package order:
1. `base`
2. `mods`
3. `patches`

Later packages override or patch earlier entries by id.

## `deleted:true` Semantics
- `"deleted": true` removes the entry from final merged content.
- Deletion is stronger than `disabled:true`.
- In the current merge rule, once a final applied layer marks an id as deleted, that id is absent in final output for that merge pass.

## Reading Patch Diff Output
Run batch validation:

```bash
/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -logFile Logs/validate_content.log \
  -projectPath "$(pwd)" \
  -executeMethod CultistTech.Editor.ContentToolsMenu.ValidateContent
```

Look for the section header:

```text
=== Content Patch Diff (N lines) ===
```

Example lines:

```text
type=recipes id=study_calm_path_a src=base file=base/recipes.json op=add before=<missing> after={...}
type=elements id=evidence src=patch_balance file=patches/patch_balance/elements.json op=patch before={...} after={...}
type=threats id=investigation src=patch_hotfix file=patches/patch_hotfix/threats.json op=delete before={...} after=<deleted>
```
