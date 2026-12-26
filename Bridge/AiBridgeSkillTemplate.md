---
name: nanamewalls-bridge
description: Allow NANAME Walls to automatically adjust its settings by communicating with the running game and a specific folder.
metadata:
  short-description: Auto-adjustment of wall settings in NANAME Walls
---

# NANAME Walls AI Bridge

Bridge directory: `{{BRIDGE_DIRECTORY}}`

The mod only reads and writes these fixed files in this directory. Never send or request arbitrary file paths. `preview_Wall.png`, `preview_Barricade.png`, and `preview_Fence.png` are bundled visual reference examples, not the current target's preview. Their companion reference settings are `reference_DefaultWall.json` and `reference_Sandstone.json` for wall patterns, `reference_Barricade.json` for the barricade, and `reference_Fence.json` for the fence.

When the bridge is enabled, `state.json`, `atlas.png`, `baseline.png`, `baseline_settings.json`, the three reference images, and reference settings are already available. Begin by reading this skill, `state.json`, and `baseline_settings.json`, and inspecting `atlas.png` and `baseline.png`. `baseline.png` captures the selected wall's initial settings without changing them; its `previewWarning` is in `baseline_settings.json`. A blank or fallback-shader baseline is not reliable for judging texture. Inspect the most relevant reference image and its companion settings: `preview_Wall.png` with `reference_DefaultWall.json` and, when useful, `reference_Sandstone.json` for wall patterns; `preview_Barricade.png` with `reference_Barricade.json` for a barricade-like solid shape; or `preview_Fence.png` with `reference_Fence.json` for an open fence. The two wall settings illustrate alternative wall patterns; do not assume both generated the same image. These are examples of the intended result, not textures or geometry to copy blindly. Compare the `BOTH` panel for the complete unobstructed join; the separate panels show the individual mesh conditions, and finish panels illustrate isolated finish meshes rather than complete blocked scenarios. Adapt the silhouette, continuous surfaces, intentional gaps, and exterior outline to the selected target's atlas. Inspect another example only when useful. Do not wait for or require a `get_state` request before inspecting the atlas or reference. If a required file is missing or unreadable, report the failure instead of designing a mesh without it.

## Protocol

1. Use a fresh, unique signed 64-bit integer `id` for each request, including across sessions. Send one request at a time: write UTF-8 JSON to `request.tmp`, then rename it to `request.json`.
2. Poll `response.json` until it contains a valid JSON object with the matching `id` and a boolean `ok`. The file may contain an old response or `{}`; its existence alone does not mean the request completed. The mod deletes `request.json` before processing, which also does not mean it completed. Allow a bounded wait; if it times out or the response is malformed, report the failure rather than treating it as success. Do not blindly retry an `apply_and_capture` or `reset` whose outcome is unknown.
3. If `ok` is false, report `error` and correct the request where possible. `get_state` is optional: it refreshes `state.json` and `atlas.png` and returns `atlas.png` in `image`. After a successful refresh, read the updated files before designing or revising the mesh. `state.json` includes `target.isProbablySolidWall` as a classification hint and `targetDefName` for the selected Def. The target wall is selected in the NANAME Walls settings' Walls tab before enabling the bridge.
4. After a matching successful `apply_and_capture` or `reset` response, read `state.json` and inspect `preview.png`. Check `warnings` and the applied values before continuing. A blank-preview warning means the game detected no visible pixels after trying its fallback shader; use it as a concrete blocker rather than claiming visual verification.
5. Only after a successful `apply_and_capture` and visual inspection meet the goal, send `{"id": <fresh id>, "action": "complete", "captureId": <id of that apply_and_capture>}` and wait for its matching successful response before reporting completion. This explicitly tells the game to display Complete; the bridge cannot see your chat response. If blocked or a visible defect remains, do not send `complete`: report the limitation instead. A reset, another application, or a change to the settings invalidates the previous capture ID.

## Adjustment workflow

Unless the user asks for a different result, the preset goal is: make two buildings connected diagonally look like one continuous diagonal link by building the required additional meshes from the selected wall's atlas. Do not ask the user to define this goal. If the atlas leaves a specific texture choice uncertain, make the best supported choice and explain it; ask only when the request itself leaves a necessary, material design decision unresolved.

RimWorld's normal map view looks down onto the XZ plane: +X is right/east, +Z is up/north, and Y is altitude/layering, not the visible height of a wall. Walls and fences are flat textured planes in this view; apparent upright posts and wall height are painted into the texture. Judge the final image in this top-down view, not as a 3D fence viewed from an angle.

Do not assume that a continuous diagonal should be a single rotated or stretched strip, or that each component needs a separate complete image. Inspect what the texture depicts and how its ordinary linked images join. Preserve the recognizable visual structure while making the intended connected surfaces continuous. For example, a palisade with upright posts may need a staircase of unsheared components, but repeated isolated posts are only a candidate, not an acceptable result if their gaps or outlines remain visible. Different walls, fences, barriers, and furniture can require different samples and geometry.

### Direction and visual acceptance

The preview's reference pair runs from the lower-left wall at `(x, z) = (0, 0)` to the upper-right wall at `(1, 1)`. In the image, +X is right and +Z is up. The connection must actually bridge those two walls: as its visible features progress from the lower-left endpoint to the upper-right endpoint, both X and Z should generally increase. A diagonal with X decreasing as Z increases runs upper-left instead and is not a valid connection, even if its pieces overlap one another.

Use the **BOTH** panel to judge the complete normal connection, not just each separate condition. Check that the visible artwork—not merely the quad bounds—reaches both original walls, fills the gap, and does not continue away from the endpoints. As a numerical sanity check for repeated or individually placed features, their visible centers should progress approximately from `(0, 0)` toward `(1, 1)`; for example `(0.25, 0.25)`, `(0.5, 0.5)`, and `(0.75, 0.75)` are intermediate positions, not prescribed post sizes or final vertices. Account for transparent padding and offset artwork when translating between quad centers and visible centers. The `North` and `South` names describe mesh conditions, not independent endpoints or directions to draw away from the reference pair.

### Seamless joins and outlines

**Mandatory acceptance check:** components intended to form a continuous surface must visually merge. A separate black outline around each repeated component, black lines between their touching sides, or background gaps between them is a failure—not an acceptable approximation. Where the source design has an outline, it should form a continuous outer contour around the connected shape, including transitions between components and the original endpoints; a missing or interrupted outer edge is also a defect. Preserve intentional openings and interior details from the original linked design. Do not send `complete` while these defects remain.

Use the target's ordinary linked images as a visual reference for which regions should touch and which gaps or dark lines are intentional. Along a surface that should be continuous, adjacent visible components must meet without background or transparent slivers, and an isolated component's outline must not remain trapped between them. Preserve the outline around the outside of the combined shape and meaningful texture details; intentionally open parts of a fence or furniture must not be filled indiscriminately. This applies to joins between extra meshes and to both original endpoints, not just to the middle of the diagonal.

Inspect the atlas for connected-state interior, side, and end artwork, rather than automatically repeating a complete isolated component. Consider separate UV crops for interior and outer edges, slightly overlapping visible opaque regions, or a suitably sampled connecting strip underneath the visible detail. Quad bounds overlapping is not enough: transparent padding, filtering, and the actual opaque artwork determine whether a visible gap remains. Adjust UVs, positions, overlap and layering together; retain the intended shapes and proportions. Compare the result with the straight linked artwork so an accidental black seam is not mistaken for a deliberate division.

If removing internal borders leaves breaks in the outer contour, repair those breaks rather than accepting an open outline or restoring outlines around every component. Where suitable atlas artwork is available, sample an edge or corner into a small connecting mesh, or adjust the outer-edge crops, geometry, overlap, and draw order so the edge joins its neighbors. Check both ends and every exposed upper and lower edge at useful zoom; preserve intentional openings and match the original style and thickness. If this cannot be achieved with the available texture and renderer, report the remaining break rather than claiming success.

The black edge may come from the texture, transparency, the material/shader, or overlapping draw order; do not assume a UV crop or geometry overlap alone can eliminate it. The bridge does not edit textures or replace the wall's shader, and its preview does not reproduce every in-game material or draw-order effect. Inspect the atlas and rendered image to distinguish what can be inferred, then verify the join in game when possible. If the source or rendering prevents a clean join, explicitly report the remaining gap or seam and the uncertainty instead of claiming success.

After each capture, inspect `BOTH` at a useful zoom from the first endpoint through every junction to the second endpoint. Check direction, visible continuity, interior outlines, continuity of the exterior outline, and preserved details separately. A staircase that merely touches at corners, shows a dark border between neighboring components, or has an unintended break in its exterior outline is not a finished continuous surface. Revise and capture again if any of these defects remain; a successful response, visible meshes, or a diagonal arrangement alone does not satisfy the goal. Do not claim in-game verification from the preview alone.

### Choosing mesh conditions

Choose conditions and as many mesh, UV, and repeat items as the appearance and in-game cases require; minimizing item count is not a goal. `North` and `South` are independently triggered parts of a diagonal connection, not mandatory halves. For a genuinely thin, open fence that needs no recessed edges, a complete connection in `South` with no `North` is often appropriate, as in the fence reference. This is not a shortcut for every non-solid or impassable object: a visually broad barricade, sandbag pile, or other filled shape may need both normal conditions, multiple surface and outline meshes, and finish meshes just like a solid wall. Evaluate the depicted geometry and reference settings, not just the classification flag. An empty individual panel is acceptable only when that condition is unnecessary for the target.

The normal conditions are not interchangeable in every in-game configuration: one can be suppressed by a neighboring obstruction while the other still draws. A single-condition design can therefore disappear in cases where its chosen condition is blocked; do not assume that `North` alone covers all links. Check relevant connections and obstructions in game, and only add another normal or finish condition if the intended appearance requires it. Do not duplicate the complete mesh in both normal conditions, which would draw it twice in the unobstructed case.

Start from the selected wall's current settings in `state.json`. Inspect its existing UVs, Verts, Repeat items, links, options, atlas, and relevant reference before deciding what to keep, change, add, or remove. If no settings were previously created, the initial state contains the wall's default settings. An empty `settingItems` collection can occur but is not itself a completed adjustment. Use `target.isProbablySolidWall` only as a hint, not a determinant of silhouette or required conditions. For broad filled shapes, account for the recessed/finished edge where a perpendicular obstruction (such as furniture to the right of an upper-right diagonal connection) blocks the join. This edge uses `SouthFinish` in that case, despite the unintuitive name. A genuinely open, thin fence may not need finish meshes, but non-solid classification alone does not justify omitting them. Do not create finish meshes just because their preview panels exist.

Actively remove items you determine are unnecessary, including obsolete Verts and Repeat items and UVs no longer referenced by retained meshes. Preserve items needed for other link conditions or in-game cases, even if they are not visible in the isolated preview; do not delete useful geometry merely to minimize item count. When removing a Verts item, remove its dependent Repeat or relink it if appropriate; keep every retained Verts linked to a valid UVs item. Choose relevant mesh behavior options, submit the complete retained and revised collection with `apply_and_capture`, inspect the resulting image, and revise/capture again as needed. Finish only after a successful application and visual inspection, or explain a concrete blocker. Treat the example below as a protocol example, not a universally correct mesh.

Compare every candidate's `BOTH` panel with `baseline.png`, the target's atlas, and the relevant example before calling it an improvement. Judge the full silhouette and width, surface coverage, recognizable texture and scale, continuity and intentional gaps, exterior outline, endpoint joins, and unwanted stretching or repeated seams. Keep the existing design if a candidate is worse; do not replace a broad connected shape with a thin strip merely because the endpoints touch. The camera may frame each panel differently, so compare shapes rather than pixel positions or apparent size. Change a small coherent set of related items at a time and inspect the resulting capture before the next change. `baseline_settings.json` retains the initial snapshot even after edits: to restore it, submit its `settings` through `apply_and_capture` using the required label-keyed item format and supported option fields. Existing `enabled` is not changed by the bridge. If no candidate meets the goal, restore the best known settings when feasible and report the remaining defect instead of sending `complete`.

### Reference settings

The `reference_*.json` files contain the game's loaded `DefaultSettings.xml` settings, including inherited common items and removed defaults. Each contains `defName` and `settings`; `settingItems` is an array like the one in `state.json`, not the label-keyed object required by `apply_and_capture`. Read the labels, `type`, `condition`, `link`, `source`, `vectors`, and repeats together to understand how surfaces, borders, fillers, and finishes combine. UV vectors use the specified `source`: `None` and other tile sources are normalized within their tile's inner image, while `Whole` uses whole-texture coordinates. Do not assume XML values are whole-atlas coordinates. The settings use each example's own artwork and are structural guidance; derive target-specific UVs and adapt geometry instead of copying blindly.

Compare the complete silhouette, width, surface coverage, texture structure, and outer border to the relevant example. For a broad filled target, a narrow strip connecting only one edge while leaving the middle empty is incomplete even if it touches both endpoints. Add the necessary surface/filler and boundary meshes, inspect `BOTH`, and check the finish conditions relevant to the target. Do not send `complete` for a visibly incomplete shape.

The atlas image is the raw main texture, without material colors or masks. It contains a 4 by 4 grid; the table gives each tile's `UVSource`, ordered left to right, with the top row first as viewed in the PNG. The named directions indicate ordinary cardinal links, not diagonal mesh directions.

| Row | UVSource values |
| --- | --- |
| Top | `DownLeft`, `DownLeftUp`, `DownLeftRight`, `All` |
| 2 | `Left`, `LeftUp`, `LeftRight`, `LeftUpRight` |
| 3 | `Down`, `UpDown`, `DownRight`, `UpDownRight` |
| Bottom | `None`, `Up`, `Right`, `UpRight` |

Each tile occupies 0.25 by 0.25 of the whole atlas, but the game samples only its centered 0.1875 by 0.1875 region, inset by 0.03125 on each side. In particular, `None` is the isolated, cardinally unlinked image in the bottom-left tile: its sampled whole-atlas UV range is `(0.03125, 0.03125)` to `(0.21875, 0.21875)`. `All` in the top-right tile is the image linked in all four cardinal directions. These are link-state images, not separate pieces of one picture; interpret their contents before choosing a sample.

`Whole` samples the entire texture. For other sources UVs are relative to the selected tile's inner image, excluding its padding: `(0, 0)` to `(1, 1)` spans that inner 0.1875 square, not the full 0.25 tile or the whole atlas. For example, `None` UV `(0.5, 0.5)` maps to whole-atlas UV `(0.125, 0.125)`. PNG coordinates start at the top left, whereas UV coordinates start at the bottom left.

`preview.png` is a top-down approximation, not an actual map render. The first two columns show the `North` (top left), `South` (top middle), `NorthFinish` (bottom left), and `SouthFinish` (bottom middle) diagonal meshes separately, positioned relative to the lower-left wall. `BOTH` (top right) combines the `North` and `South` meshes for an unobstructed diagonal connection; inspect it for the overall appearance as well as inspecting the individual panels. Each panel also shows `NoLinked` meshes at both walls, and a pair of diagonally arranged original wall tiles unless `skipOriginalPrint` is enabled. The two walls have no cardinal neighbors: with `noChangeLinkState` their original tiles are both `None`; otherwise the preview uses `UpRight` for the lower wall and `DownLeft` for the upper wall. These are not the only possible in-game link states. The panels do not simulate real blockers, other cardinal neighbors, automatic dents, V shapes, `HalfLinked` / `LinkedOther`, mirrored directions, special rendering, or all material draw-order effects. A finish panel shows only the corresponding finish mesh, not an automatically generated blocker or dent. Verify the complete connection and those effects in game rather than inferring them from this image.

For each Verts quad the four vectors correspond to UV vectors in the same order. When a design uses similar artwork repeatedly along a regular path, consider a `Repeat` item linked to that Verts item instead of manually defining many similar pieces. A Repeat divides the quad along the 0-to-3 and 1-to-2 edges and maps the complete selected UV quad onto every division; it does not place independent untransformed copies or translate an existing quad. The overall vertices determine each division's size, skew and spacing. A slanted or skewed repeated quad can distort individual features, and repeated UVs may reproduce unwanted internal outlines or gaps. Inspect the capture at both ends and every join, including the exterior outline. Use separate Verts items for distinct end caps, outline repairs, uneven spacing, or whenever Repeat cannot preserve the intended shape and seamless joins; do not sacrifice visual correctness merely to reduce item count.

### Options

- `enabled`: enables diagonal wall rendering.
- `noChangeLinkState`: keeps the original wall's vanilla cardinal-link texture selection even with diagonal links. For a palisade whose isolated `None` tile already depicts the desired upright post, consider enabling it so an isolated diagonal pair retains those posts; actual cardinal neighbors still select their ordinary linked tiles. Otherwise diagonal links may change the original wall texture before extra meshes are drawn. Inspect the atlas and both cases rather than applying this option blindly to every wall.
- `skipOriginalPrint`: suppresses the original wall in the diagonal case; the implementation still draws it in some cases with ordinary cardinal links.
- `allowVShaped`: allows simultaneous upper-left and upper-right diagonal connections without the usual automatic dent.
- `forceDent`: forces an automatic dent in the wall's `Thing.Rotation` direction when that automatic check applies. Normal walls face north; this is mainly useful for special rotatable walls.
- `forceDentOpposite`: similarly forces an automatic dent opposite to `Thing.Rotation`. Explicit connection modes can take precedence over either forced-dent option.

`reset` clears the settings and writes the empty result to the selected wall; do not use it to inspect, clean up, or obtain the initial state.

Requests are limited to 64 KiB. Each request must be a JSON object with `id` and `action`.

Supported actions:

- `get_state`: optionally refreshes `state.json` and `atlas.png` and returns the image filename in `image`; both files already exist when the bridge starts.
- `capture_current`: captures the current settings to `preview.png` without changing or saving them; use `{"id": <fresh id>, "action": "capture_current"}`. It does not replace `baseline.png`, and its ID cannot be used as `captureId` for `complete`.
- `apply_and_capture`: replaces the entire `settingItems` collection, optionally updates mesh behavior options, captures `preview.png`, and returns applied values.
- `reset`: clears all setting items and captures `preview.png`. It does not restore the selected wall's defaults.
- `complete`: marks the current adjustment complete in the game. It requires `captureId` matching the latest successful `apply_and_capture` for the unchanged settings; it does not apply or validate the visual result. `state.json` reports `isComplete` and `lastAppliedCaptureId`.

The bridge starts with the wall's current settings. `state.json` lists `settingItems` as an array, but each `apply_and_capture` request must provide a label-keyed object containing **every** UVs, Verts, and Repeat item to retain or add; omitted items are deleted, and an empty object clears them all. For each array item use its `label` as the object key and include only the fields required for that item type, not the extra serialization fields. Use the optional `options` object to let the AI decide the detailed mesh behavior; include only the boolean values being changed, and omitted options keep their current values:

```json
{
  "id": 1,
  "action": "apply_and_capture",
  "patch": {
    "options": {
      "allowVShaped": true,
      "noChangeLinkState": false,
      "skipOriginalPrint": false,
      "forceDent": false,
      "forceDentOpposite": false
    },
    "settingItems": {
      "NorthUVs": {
        "type": "UVs",
        "source": "Up",
        "vectors": [[0, 0, 0], [1, 0, 0], [1, 1, 0], [0, 1, 0]]
      },
      "NorthVerts": {
        "type": "Verts",
        "visible": true,
        "condition": "North",
        "link": "NorthUVs",
        "vectors": [[-0.2, 0, 0.4], [-0.5, 0.01, 0.45], [0.5, 0.01, 1.4], [0.8, 0, 1.4]]
      },
      "NorthVertsRepeat": {
        "type": "Repeat",
        "link": "NorthVerts",
        "repeat": 3
      }
    }
  }
}
```

Available options are `noChangeLinkState`, `skipOriginalPrint`, `allowVShaped`, `forceDent`, and `forceDentOpposite`. Consider the wall design and its linking/printing behavior when choosing them. Both `forceDent` and `forceDentOpposite` may be enabled together. The current values are included in `state.json`; `apply_and_capture` includes only specified options in `applied`.

Each `UVs` item requires `source` and exactly four `vectors`; valid sources are `None`, `Up`, `Right`, `UpRight`, `Down`, `UpDown`, `DownRight`, `UpDownRight`, `Left`, `LeftUp`, `LeftRight`, `LeftUpRight`, `DownLeft`, `DownLeftUp`, `DownLeftRight`, `All`, and `Whole`. Each `Verts` item requires `visible`, a `condition`, a `link` to a UVs item, and exactly four `vectors`; valid conditions are `North`, `NorthFinish`, `South`, `SouthFinish`, `NoLinked`, `HalfLinked`, and `LinkedOther`. Each `Repeat` item requires a `link` to a Verts item and an integer `repeat`.

Vertex coordinates are clamped to x/z `[-2, 2]`, y `[-0.1, 0.1]`; UV coordinates to `[0, 1]`; repeats to `[1, 32]`. Vectors use `[x, y, z]`; UV z values are ignored and saved as zero. Invalid JSON, unknown properties, missing or invalid fields, broken links, duplicate repeat links, and non-finite numbers are rejected without applying a partial patch. Clamping is reported in `warnings`.

Responses include the request `id`, `ok`, `applied`, `image`, `warnings`, and `error` fields. `warnings` may report a blank preview or a flat fallback shader. Optional session logs can be enabled in the settings UI; `log.jsonl` is stored in the bridge directory and is not part of the request/response protocol. The bridge uses local files only and opens no network ports.
