# Laser Slice: implementation plan

## Context

The repo holds a design spec (`laser-slice-prototype.md`), coding conventions, two asset packs and a Unity project. Phases 1–4 were built with 2D physics. After the Phase 4 trial, **the game moved to 3D physics that cuts the toys' own models** (decided 2026-12-22). Phase 4b replaced the 2D cutting code and is checked in the Editor; its phone check is still open. This plan takes the project to the six-level playable prototype, one phase per Claude Code session, without re-auditing the project each time.

Slicing is the main technical risk, so it gets proven on a phone before the rest is built. Known problems the plan has to handle: centre cuts can lock into an arch, convex colliders bridge dents, the wagon has no wide flat top, and TextMeshPro resources were missing.

**How to read this:** **[V]** means verified in the project during planning. **[S]** means shown by my offline simulation, still to be confirmed in Unity. **[R]** means recommendation. Unmarked instructions are recommendations.

**Decisions you made during planning**
- Level 1 balances the block on **two close-set pegs**, so both halves tip outward. This replaces "bridges a single opening".
- **No audio in the first build.** This departs from the spec's section 7. Visual feedback and optional haptics carry the feel.

---

## 1. Project audit and current state

### Current state (2026-12-22)

| Area | State |
|---|---|
| 3D cutting | Built in Phase 4b. `Game.unity` runs on it: block `A` on close-set pegs, a duck and a wagon on shelves |
| Code | `GameController`, `CutInput`, `BoardCamera`, `SliceSettings`, `PieceField`, `CuttableBody`, `MeshSlicer`, `PieceMesh`, `CutEdgeBand`, `WagonModelTool` |
| 2D code and trial | Removed, with their tests, scenes and assets |
| Physics setup | `Board`, `Peg`, `Ramp`, both physics materials and the collision matrix are 3D |
| Toy prefabs | `Block_A`, `Block_0`, `Duck` and `Wagon` variants in `Assets/Prefabs/Toys` |
| Read/Write | On for `duckRubber`, `cube_ABCDFE` and `cube_567890`. Not needed for `trainTrailer_1`: the wagon is cut from `WagonModel.asset` |
| Tests | 32 Edit Mode tests (`MeshSlicerTests`, `PieceFieldTests`) |
| Checked | Play Mode with simulated touches |
| Phone | No development build and no phone check yet |

### Project at planning time [V]

| Area | Fact | Consequence |
|---|---|---|
| Editor | 6000.3.24f1, URP 17.3, Linear, Input System only, Android + iOS modules installed | Matches conventions |
| Code | No `Assets/Scripts`, no tests. One scene: `Assets/Scenes/SampleScene.unity`, perspective camera | Clean start |
| Active build target | iOS | Switch to Android for device checks |
| Orientation | Auto-rotate (`defaultScreenOrientation: 4`) | Set to Portrait |
| Identifiers | Template values, company is `DefaultCompany` | Set before the first device build |
| Mobile URP asset | Render scale 0.8, MSAA off, main shadow map 1024, shadow distance 50, SRP Batcher on, additional lights on | Too soft for thin cut edges. Change in Phase 2 |
| Physics 2D | Fixed step 0.02, gravity -9.81, 8/3 iterations, all layers collide, `MaxPolygonShapeVertices` = 8 | Change step and matrix. Outlines above 8 vertices become several shapes |
| Frame rate | Nothing sets it. Mobile defaults to 30 | Set `Application.targetFrameRate = 60` |
| Audio | 0 clips in the whole project | Audio skipped by decision |
| Git | Private GitHub repo with an MIT `LICENSE`; both paid asset packs are committed | Do not make it public in this state: the packs' licences do not allow redistribution |

### Dependencies

| Package | Status [V] | Use [R] |
|---|---|---|
| PrimeTween 1.5.3 | Installed, compiles, auto-referenced | Beam flash, HUD ticks, panels, collector pulse |
| UniTask | Installed (unpinned git URL, locked by hash) | Short sequences: ready settle, success delay |
| Init(args) 1.5.9 | Embedded, compiles | **Not used.** One scene and no swappable services, so there is nothing to inject. Conventions call for inspector references here |
| ZLinq 1.6.1 | Installed | **Not used.** No hot-path query needs it; plain `for` loops |
| Input System 1.20, uGUI 2.0 / TMP, Test Framework 1.6 | Installed | Input, UI, tests |
| AI Navigation, Visual Scripting, Timeline, Multiplayer Center | Installed, unused | Leave alone |

**Add no packages.** One setup gap [V]: **TMP Essential Resources are not imported.** `TextMeshPro/Distance Field` is not found and the Layer Lab fonts I checked load with `InternalErrorShader`. Text will not render until you import them (Phase 1).

### Toy meshes [V]

Every pack prefab is a root plus one child carrying `MeshFilter`, `MeshRenderer`, 3D `Rigidbody` and convex `MeshCollider`. All use one material, `Atlas_Warcool_v2` (URP Simple Lit, 2048² palette atlas, 0.1 emission). Meshes were not Read/Write enabled at planning time. Cutting at run time needs it on for every cuttable model.

| Toy | Verts / tris | Silhouette ÷ convex hull | Finding |
|---|---|---|---|
| `cube_ABCDFE`, `cube_567890` | 326/206, 308/195 | 0.97 | Nearly ideal. Letters are geometry coloured through the atlas |
| `duckRubber` (view from +X) | 418/502 | **0.89** | Works. Gaps are the nape/tail and under the bill. Smooth-shaded, not faceted |
| `trainTrailer_1` (view from +X) | 484/380 | **0.65** | Couplers stick out both ends, two studs sit on top, and the body is nearly square (0.31 × 0.29). **There is no wide flat top** |

- **Dents are bridged:** a moving 3D body needs a convex collider, so the empty part of each silhouette is solid to physics: about 11% of the duck's hull and 35% of the unmodified wagon's.
- **Wagon fix:** no wagon vertices lie within 0.02 of the mid-plane, so pushing the two halves apart in a saved copy of the model lengthens the body without distorting the wheels.
- **Block faces confirmed upright:** `F` seen from +Z, `A` seen from +Y with screen-up = -Z, `0` seen from +Z. Other faces are rotated in the mesh, so those need a roll when the toy is placed.

---

## 2. Technical feasibility assessment

**Verdict: feasible.** The game cuts the pack's toys at run time under 3D physics locked to the board plane, so far in the Editor [V]. Open costs: convex colliders (Finding C) and speed on a phone.

### Finding A: centre cuts can lock into an arch [S]

When two halves tip *toward* each other, their top corners meet and they hold each other up. I tested a 3 × 3 block with a small flat Python rigid-body solver (not Unity's physics):

| Support | Result |
|---|---|
| Flat ledges, opening 60–87% of block width | A centre cut never cleared both halves, even at friction 0.02–0.05 |
| Pegs outside each half's centre of mass | A centre cut left both halves stuck, except in a few sharp-cornered runs at friction 0.05 |
| Extra "push apart" impulse after the cut | No help, often worse |
| **Two pegs at ±1/6 of block width or closer** | **Both halves cleared for all 7 cuts tried, at friction 0.05, 0.15 and 0.3** |

**Layout rule** (from a flat simulation, confirmed in Unity's 3D physics in Phase 4b: pegs at ±0.5 clear a 3.0 block for cuts at −0.3, 0 and +0.3, and pegs at ±1.2 jam a centre cut [V]): put supports *inside* each half's centre of mass when a cut should clear, and *outside* when it should jam. Level 1 uses the first. Level 2 uses the second, which is exactly the "centred cut versus diagonal" lesson the spec wants.

### Finding B: area scoring makes the big toy matter most

A 4.4 × 2.3 wagon is roughly 70% of Level 3's material even with three small blocks on it. Freeing the blocks alone can never reach 90%. Every layout needs a planned route for the large toy as well.

### Finding C: convex colliders bridge dents [V]

In the trial the pack's duck collided with its own 76-triangle mesh, which at 3.8 wide sits 0.5–0.8 above the nape. A small block dropped on the duck slid off that slope. The game now builds each hull from the drawn model, and the nape is still bridged. This is accepted with the 3D approach. If it spoils Level 4 or feels wrong in play, give a piece several convex colliders instead of one (not built).

### Finding D: rotation locks follow the body's inertia axes [V]

Unity applies a `Rigidbody`'s rotation locks along its principal axes of inertia, not the board's axes. A toy turned to show its side therefore cannot roll on the board and can tip toward the camera (the trial's duck did). `CuttableBody.LockToBoard` points one principal axis along the view axis and makes the inertia equal on all three. Any other body that must stay in the plane needs the same.

### Assumptions still to validate

| Assumption | Where |
|---|---|
| 3D physics locked to the plane reproduces the arch and peg results | Confirmed in the Editor |
| Cutting the duck is fast enough on a phone (about 3–5 ms in the Editor on a Mac) | Phase 4b gate |
| Stacks of convex pieces stay still and do not pop apart | Phase 5 |
| The duck and wagon read well at phone size | Phase 4b gate |
| 3D physics can be stepped in an Editor test scene | Confirmed: a preview scene has its own physics scene |
| Cancelled touches do not arrive as a normal release | Phase 4b on device |
| 60 fps on the chosen Android phone (**you need to name the device**) | Phases 4b and 11 |

---

## 3. Key technical decisions and rationale

| # | Decision | Why |
|---|---|---|
| 1 | **3D physics locked to the board plane, cutting the toys' own models** (changed after Phase 4, replaces 2D outlines) | Uses the pack's objects as they are, with no outline to author. See comparison below |
| 2 | **Use the pack's own material** | Pieces are lit like the original toys, with nothing to bake |
| 3 | **Convex colliders built from the drawn model**, for whole toys too | A moving body cannot use a concave mesh collider. One rule, so the shape does not change at the first cut |
| 4 | **The cut test uses the drawn model, not the collider** | A stroke through the empty nape must cost nothing |
| 5 | Pieces keep the toy's **original local space**; a split clips the parent's triangles | Positions and UVs stay on the original surface, so markings stay put |
| 6 | On a cut, the parent object becomes child A; other children come from a pool | One pooled object per new piece, no leftover duplicate |
| 7 | Cut and collection run in **one `FixedUpdate`, collect first, then cut** | Gives the fixed order the spec asks for |
| 8 | Collection is a **position check only**, no trigger | `centre of mass.y < line` cannot be tunnelled through and cannot fire twice |
| 9 | **A level is a prefab** with a `Level` component | You see the real layout while editing. Retry = destroy and re-instantiate |
| 10 | Gestures through uGUI pointer events on a full-screen panel **behind** the HUD | One path for mouse and touch. HUD touches are excluded by draw order; pointer id rejects a second finger |
| 11 | Pause with `Time.timeScale = 0` | Stops physics and `FixedUpdate` together |
| 12 | Fixed step **1/60**, interpolation on, max timestep 0.1 | Matches 60 fps and avoids catch-up spirals |
| 13 | Hardware friction 0.05 with combine mode `Minimum`, toy-to-toy 0.4 | Pieces slide off ramps but stacks hold. Values need re-tuning in 3D |
| 14 | **No asmdefs, no DI container, no event bus** | Per conventions |
| 15 | No saved progress. A launch starts at Level 1 | Not in the spec |
| 16 | Each body's inertia is equal on all axes, with a principal axis along the view axis | Keeps the rotation locks on the board's axes (Finding D) |

### 2D and 3D compared

| | 2D outline + trimmed model (Phases 3–4) | 3D physics, the toys' own models (chosen) |
|---|---|---|
| Per toy | A baked model copy and outline | The pack's prefab, with Read/Write on |
| Collision shape | Follows dents | Convex, dents bridged |
| Work per cut | Trims the model to each outline | Clips and groups triangles; about 3–5 ms for the duck in the Editor |
| Cut edges | Built | Built |
| Stroke rules | All built and tested | All built and tested |
| Tests | 34 Edit Mode tests (removed) | 32 Edit Mode tests |

History: a flat baked picture came first and left a fringe, then 2D outlines with the trimmed model, then this. The 2D code and the 3D trial were removed in Phase 4b.

---

## 4. Recommended architecture

Small, concrete classes. No interfaces: nothing has two implementations.

### Classes

| Class (namespace `LaserSlice.*`) | Type | Status | Responsibility |
|---|---|---|---|
| `Gameplay.GameController` | MonoBehaviour | Exists, extend | Level list, state, moves, progress, win/lose. Owns the one `FixedUpdate`. Calls HUD and effects directly |
| `Gameplay.PieceField` | MonoBehaviour | Exists, extend | Owns live pieces and, from Phase 5, the pool. `Load`, `Cut`, `Collect`, `IsSettled`, `Clear` |
| `Gameplay.CuttableBody` | MonoBehaviour | Exists, extend | One piece: mesh, contribution, `Rigidbody`, convex `MeshCollider` |
| `Gameplay.MeshSlicer` | static | Exists | Pure geometry: stroke test, clip, group loose parts, area, guards |
| `Gameplay.PieceMesh` | class | Exists | A piece's triangles and the cut lines it remembers |
| `Gameplay.CutEdgeBand` | static | Exists | Writes a fragment's mesh with its cut-edge bands |
| `Gameplay.SliceSettings` | ScriptableObject | Exists, adjust | Tuning values: guards, budget, settle times, cut-edge material |
| `Gameplay.Level` | MonoBehaviour on prefab root | New | Moves, target, optional guide line, verified cuts |
| `Gameplay.CutInput` | MonoBehaviour | Exists | Pointer events to a board-space segment |
| `Gameplay.LaserBeam` | MonoBehaviour | New | Preview, cut flash, failed-cut dim |
| `Gameplay.BoardCamera` | MonoBehaviour | Exists | Fits the board to any portrait ratio |
| `Gameplay.BoardEffects` | MonoBehaviour | New | Pooled particles, collector highlight |
| `UI.HudView`, `UI.PanelsView` | MonoBehaviour | New | Display and button wiring only |
| `Services.Haptics` | static | New | Optional light tap, Phase 10 |
| `Editor.WagonModelTool` | Editor tool | Exists | Saves the lengthened, cropped wagon mesh |

Removed in Phase 4b: `PolygonSlicer`, `FragmentMeshBuilder`, `CuttableTemplate`, `ToyArtworkBaker`, `Trial3DCutter`, `ArtworkCapture.shader`, the two 2D test files, `ToyTest.unity`, `Physics3DTest.unity` and the baked toy assets.

### Data ownership and lifecycle

- **Toy prefabs and settings:** read-only assets. Runtime never writes to them, and never changes or destroys the pack's meshes.
- **Level instance:** created by `PieceField.Load`, destroyed on retry or next.
- **Pieces:** `PieceField` is the only owner. Authored pieces live in the level instance; pooled fragments are returned on clear.
- **Meshes:** a whole toy shows the pack's mesh. A cut piece writes into one mesh of its own and destroys it in `OnDestroy`.
- **Score:** each piece holds a contribution (its share of the level's starting area). A piece's area is that of its collision shape seen from the camera [R]. `GameController` holds the collected sum.
- **Explicit setup:** pieces use an `Initialize` method, not `Awake`, so Edit Mode tests can drive them.

### Game states

```mermaid
stateDiagram-v2
    [*] --> Ready
    Ready --> Playing: 0.5 s settle done
    Playing --> Settling: moves reach 0
    Playing --> Won: collected ≥ target
    Settling --> Won: collected ≥ target
    Settling --> Lost: pile at rest below target
    Won --> Ready: Next
    Lost --> Ready: Retry
    Playing --> Ready: Retry from pause
```

Pause is a separate flag, not a state, so resuming returns to exactly where play stopped.

### Scene and prefabs

```text
Game.unity
├─ GameController            (GameController, PieceField, BoardEffects)
├─ Main Camera               (BoardCamera, orthographic)
├─ Directional Light
├─ Board                     (backdrop, frame, side walls, collector, scenery)
├─ LaserBeam                 (two LineRenderers: dark outline, bright core)
├─ LevelRoot                 (level instance goes here)
├─ Canvas
│   ├─ CutInputArea          (transparent Image, CutInput; first = behind everything)
│   ├─ SafeArea / Hud
│   └─ Panels                (Pause, Result)
└─ EventSystem               (InputSystemUIInputModule)

Level_0N.prefab              Toy prefab variant (one per toy)
├─ (Level)                   ├─ root: placement and uniform scale
├─ Hardware (pegs, ramps)    └─ pack child: MeshFilter, MeshRenderer,
└─ Pieces (toy × n)                          Rigidbody, MeshCollider, CuttableBody
```

### Layers

`Piece` and `Hardware`, set in the 3D collision matrix. Piece–Piece and Piece–Hardware collide; everything else is off. Particles have no collision.

### Editor tooling

1. Wagon model tool.
2. Level gizmos on `Level`: guide line and each piece's **percentage of the total**, so Finding B is visible while authoring.

No custom level editor. Prefab mode does that job.

---

## 5. Folder and file structure

```text
Assets/
├─ Scenes/Game.unity
├─ Scripts/
│   ├─ Gameplay/   (classes above)
│   ├─ UI/         HudView.cs, PanelsView.cs
│   ├─ Services/   Haptics.cs
│   └─ Editor/     wagon model tool          → LaserSlice.Editor
├─ Art/
│   ├─ Toys/       wagon mesh, cut-edge material
│   ├─ Hardware/   ramp, peg and board meshes and materials
│   └─ Effects/
├─ Prefabs/        Toys/, Peg, Ramp, Board, UI/
│   └─ Levels/     Level_01 … Level_06
├─ Settings/       SliceSettings.asset, PhysicsMaterial ×2
└─ Tests/Editor/   MeshSlicerTests, PieceFieldTests, LevelTests, PlayModeFlowTests
```

- **Assemblies:** none added. Runtime goes to `Assembly-CSharp`, `Editor` folders to `Assembly-CSharp-Editor`, which already references the test framework [V].
- Inside `LaserSlice.Editor`, write `UnityEditor.Editor` in full to avoid a name clash.
- `Core/` is not created: there is nothing to put in it.

---

## 6. Asset integration strategy

Third-party folders stay untouched, except that Read/Write is turned on for models that need it. Paths below are under `Assets/Low-Poly_Mega_Pack/Prefabs/`.

| Gameplay role | Asset | Path | Changes | Preparation |
|---|---|---|---|---|
| Block, letters | `cube_ABCDFE` | `Toys-Low_Poly_Big_Pack/cube_ABCDFE.prefab` | None | Face `A` (+Y) or `F` (+Z) to the camera |
| Block, numbers | `cube_567890` | `Toys-Low_Poly_Big_Pack/cube_567890.prefab` | None | Read/Write on; face `0` (+Z) to the camera |
| Duck | `duckRubber` | `Toys-Low_Poly_Big_Pack/duckRubber.prefab` | Collider from the drawn model | View from +X |
| Wagon | `trainTrailer_1` | `Toys-Low_Poly_Big_Pack/trainTrailer_1.prefab` | Lengthen midspan, crop couplers and studs | View from +X; cut from a saved copy (`Laser Slice ▸ Build Wagon Model`), so no Read/Write |
| Peg face | `bolt` | `Tools-Low_Poly_Big_Pack/bolt.prefab` | Visual child only, rotate head to camera | Nested in `Peg` prefab, peg disc custom |
| Ramp ends | `hex_nut` | `Tools-Low_Poly_Big_Pack/hex_nut.prefab` | Visual child only | Nested in `Ramp` prefab, ramp bar custom |
| Scenery | `wooden_toolbox`, `hammer`, `paint_brush`, `cable_reel` | `Tools-Low_Poly_Big_Pack/<name>.prefab` | Visual child only, on the frame | Placed in `Board` prefab |
| Board, frame, collector | none | n/a | n/a | Simple boxes, muted cool material |

- **Hardware and scenery:** make new prefabs that reference the pack **mesh and material** directly. Prefab variants would carry the 3D `Rigidbody` and `MeshCollider` along.
- **Colour:** the toys are warm (red, orange, yellow, purple). Use a muted blue-grey board and dark slate hardware.
- **Cut face:** pale cream plus a thin dark outer line, since cream alone is weak against yellow. One material for all toys.
- **Size:** uniform scale on the toy prefab's root. Starting widths: duck 3.8, large block 3.0, small block 1.1, wagon 4.4 (2.3 tall).
- **Depth:** toys keep their full depth (the duck is about 2.6 deep at 3.8 wide), so the backdrop sits behind them (z ≈ 1.8) and pegs and ramps sit at z = 0.

### Preparing a toy

1. Turn on Read/Write in the model's import settings.
2. Make a prefab variant; rotate it to its view and scale the root. Centre it on the board plane: the `A` view of `cube_ABCDFE` sits 1.5 units off, so its variant offsets the child.
3. Lock the body to the board plane and give the convex `MeshCollider` the drawn mesh.
4. Wagon only: build the modified mesh and use it for both the filter and the collider.

### Layer Lab UI

Paths under `Assets/Layer Lab/GUI Pro-CasualGame/`. All components I inspected have no missing scripts [V].

| Use | Asset |
|---|---|
| Pause button | `Prefabs/Prefabs_Component_Buttons/Button_Square05_Blue` + `Pictoicon_Control_Pause` |
| Retry | `Button_Circle128_Dark` + `Pictoicon_Refresh` |
| Next, Resume | `Prefabs_Component_Buttons/Button01_175_BtnText_Green` |
| Progress bar | `Prefabs_Component_Sliders/Slider_Basic01_DemoBlue` (has fill, no handle) |
| Moves and level pills | `Prefabs_Component_Labels/Label_Round01_Black` |
| Pause and result panel | `Prefabs_Component_Popups/Popup01_Single_Navy`, narrowed |
| Text | `ResourcesData/Fonts/LilitaOne-Regular SDF` (scales freely; the "Outline" fonts are fixed-size bitmaps) |

- **Do not reuse** the `Prefabs_DemoScene_Panels` screens: they are 2560 × 1440 landscape.
- Make project-owned prefab variants under `Assets/Prefabs/UI/`.

---

## 7. Slicing algorithm and geometry strategy

### One stroke

```mermaid
flowchart TD
    A[Finger lifts: store board-space segment] --> B[Next FixedUpdate]
    B --> C[Collect pieces below the line]
    C --> D[For each live piece, snapshot count]
    D --> E{Both ends outside and<br/>passes through the model somewhere?}
    E -- no --> D
    E -- yes --> F{Fragments pass<br/>area and width guards?}
    F -- no --> D
    F -- yes --> G{Fragment budget left?}
    G -- no --> D
    G -- yes --> H[Split: parent becomes A, pool gives the rest]
    H --> D
    D -- done --> I{Anything split?}
    I -- yes --> J[Spend one move, flash]
    I -- no --> K[Dim line, no cost]
    J --> L[Physics step]
    K --> L
```

### Steps for one piece

`MeshSlicer` does steps 1–6, and `CuttableBody` with `PieceField` steps 8–10. Step 7 arrives with scoring (Phase 6).

1. **Cut plane.** The plane holds the stroke and the view axis, so the camera sees it edge-on. Take each vertex's signed distance from it.
2. **Stretches.** Project the places where triangles cross the plane onto the stroke. Merged, they are the stretches of the line inside the toy, measured on the drawn model.
3. **Segment test.** If either end of the stroke is inside a stretch, leave the piece whole. Cut the stretches that lie between the ends and leave the others.
4. **Clip.** Split every crossing triangle into its two sides, interpolating position, normal and UV. No cap faces.
5. **Group.** Triangles that share vertex positions are one part. Merge parts that touch as the camera sees them (eyes, beak, block faces), because cut faces are open and a piece's front and back can share no surface. Never join the two sides of a cut. A part with no cut edge joins the nearest piece. One stroke can give three or more pieces.
6. **Guards.** A stretch whose cut would leave a piece below the minimum area or width is left uncut, and the other cuts still happen.
7. **Contribution.** Share the parent's contribution in proportion to the pieces' areas. The last piece takes the remainder, so the sum is exact.
8. **Mass** in proportion to area. Unity derives the centre of mass from the collider; the inertia is then set as in Finding D.
9. **Motion.** Read the parent's angular velocity and its point velocity at each child's centre of mass *before* changing anything. No separating impulse (Finding A). Cap the push-out speed, so a new collider that overlaps a neighbour does not fire it away.
10. **Collider.** A convex `MeshCollider` from the piece's mesh, locked to the board plane (Finding D).

### Piece mesh

| Part | Geometry | Material |
|---|---|---|
| Body | The model's triangles, clipped | The pack's atlas material |
| Cut edges | A narrow band beside each cut on the triangles facing the camera, lifted slightly toward it (second submesh) | `CutEdge` material, shared by all toys |

Earlier cut edges stay visible because each piece remembers its cut lines, and the bands are rebuilt from them.

### Starting values (`SliceSettings`)

| Value | Start | Value | Start |
|---|---|---|---|
| Minimum fragment area | 0.08 | Cut-edge band | 0.08 |
| Minimum fragment width | 0.18 | Maximum push-out speed | 1 |
| Live piece budget | 48 | Minimum drag | 3% of screen width |

For scale: a small block is 1.1 wide with an area of 1.21.

### Allocation and speed

- Every cut makes new meshes, so zero allocation per cut is not a target. Reuse the working lists. No per-frame allocations.
- One cut of the duck takes about 3–5 ms in the Editor on a Mac. Target: 8 ms for the largest stroke on the phone [R].
- If that is missed, profile first; then consider Unity's `MeshData` API or jobs.

---

## 8. System dependency diagram

```mermaid
flowchart LR
    CutInput -->|segment| GameController
    CutInput --> LaserBeam
    GameController --> PieceField
    GameController --> HudView
    GameController --> PanelsView
    GameController --> LaserBeam
    GameController --> BoardEffects
    PieceField --> CuttableBody
    PieceField --> Level
    PieceField --> MeshSlicer
    PieceField --> SliceSettings
    MeshSlicer --> PieceMesh
    CuttableBody --> CutEdgeBand
    PanelsView -->|buttons| GameController
```

`MeshSlicer` depends only on `PieceMesh`, which makes it fully testable. References are assigned in the inspector and checked once in `Awake`.

---

## 9. Detailed implementation phases

**Working method for every phase**
- Claude writes scripts and compiles with `/check-unity`. **You do the Editor steps**, as your conventions require, unless you ask Claude to.
- Each phase ends compiled, with a clean console and existing tests passing.
- "Claude" times cover writing and compiling. "You" times are rough guesses for Editor work, tuning and device checks.

### Phase 0 — Audit and validation: done

Covered by sections 1–2. Before Phase 3, choose the target Android phone.

### Phase 1 — Project setup (done)

- **Objective:** a correctly configured project and a place for the plan.
- **Prerequisites:** none.
- **Tasks:** save this plan as `implementation-plan.md` in the repo and link it from `CLAUDE.md`. Create the folders. Add `SliceSettings`. Allow `IEnumerator` for files in `Assets/Tests` in `.claude/hooks/check-conventions.sh`, because Unity's `[UnityTest]` requires it.
- **Files:** `SliceSettings.cs`, `CLAUDE.md`, the hook script.
- **Editor setup:**
  1. Window ▸ TextMeshPro ▸ Import TMP Essential Resources.
  2. Player: Portrait, company name, Android and iOS identifiers.
  3. Time: fixed step 0.0166667, maximum 0.1.
  4. Layers `Piece` and `Hardware`; set the 2D collision matrix.
  5. Create `Game.unity`, put it first in the build list.
- **Deliverable:** configured project with an empty game scene.
- **Acceptance:** compiles; a TMP label using `LilitaOne-Regular SDF` renders correctly.
- **Testing:** enter Play Mode in `Game.unity`; no console errors.
- **Risks:** TMP import adds `Assets/TextMesh Pro`; commit it separately.
- **Effort:** Claude ~5 min, you ~1 h.

### Phase 2 — Board, camera, physics foundation (done in 2D; moved to 3D in Phase 4b)

- **Objective:** a board that fits every supported phone, with working physics.
- **Prerequisites:** Phase 1.
- **Tasks:**
  - Board space: x −4.5 to 4.5, y 0 to 13, collection line at y = 0.
  - `BoardCamera`: orthographic size = the larger of `10 / (2 × aspect)` and `17.6 / 2`. This keeps full width and leaves room for the HUD. Recompute when the screen size changes.
  - Set the 60 fps target in `GameController`.
- **Files:** `BoardCamera.cs`, `GameController.cs` (minimal).
- **Editor setup:**
  1. Build `Board`, `Peg` and `Ramp` prefabs with 2D colliders, plus side walls well above the board.
  2. Two physics materials: Piece (friction 0.4, bounce 0.1), Hardware (friction 0.05, combine `Minimum`).
  3. Mobile URP asset: render scale 1, MSAA 4×, additional lights off, shadow distance ~30.
  4. One directional light, slightly above and left.
- **Deliverable:** a box dropped at the top reaches the bottom.
- **Acceptance:** full width visible at 9:16, 9:19.5 and 9:21. The box slides off a 25° ramp. Shadows land on the board.
- **Testing:** Device Simulator at the three ratios; a 2 m/s-plus drop shows no tunnelling through pegs.
- **Risks:** shadow quality at ortho scale. Tune distance and bias.
- **Effort:** Claude ~10 min, you 3–4 h.

### Phase 3 — Slicing proof of concept (done in 2D, replaced by Phase 4b)

- **Objective:** prove the core mechanic on one letter block, on a phone.
- **Prerequisites:** Phase 2 and a test phone.
- **Tasks:**
  1. `PolygonSlicer` with its tests **first**.
  2. `ToyArtworkBaker`, for blocks.
  3. `CuttableTemplate`, `CuttableBody`, `FragmentMeshBuilder`, single-piece `PieceField.Cut`.
  4. `CutInput` and a plain preview line.
  5. Reproduce Finding A in Box2D: pegs at ±0.5 versus pegs at ±1.2.
  6. Check that a preview scene can step 2D physics for tests.
- **Files:** the classes above, `ArtworkCapture.shader`, `PolygonSlicerTests.cs`, `FragmentTests.cs`.
- **Editor setup:** bake `Block_A`. Create `CuttableBody.prefab`. Place a size-3 block on two pegs at x = ±0.5. Add the canvas, `CutInputArea` and EventSystem. Make a development build.
- **Deliverable:** cut through the letter A on a phone and watch both halves fall.
- **Acceptance:**
  - Each half shows the correct part of the letter, with no leftover original.
  - Re-cutting a half works and keeps the earlier cut edge.
  - Area is conserved within 0.01%. A moving block keeps its path after a cut.
  - Both halves clear for centre cuts and ±10% offsets.
- **Testing:** all slicer tests; 20 cuts by hand on the device; `Physics 2D` debugger to compare collider with mesh.
- **Gate:** if centre cuts still jam on close-set pegs, or the visuals and colliders disagree, stop and fix here. Do not start Phase 4.
- **Risks:** Box2D differs from my simulation.
- **Effort:** Claude 20–30 min, you ~1 day.

### Phase 4 — Low-poly toy integration (done in 2D, replaced by Phase 4b)

- **Objective:** duck and wagon are recognisable and honest about their shape.
- **Prerequisites:** Phase 3 gate passed.
- **Tasks:** baker adds midspan stretch, cropping, silhouette tracing and the model copy. Mesh builder trims the model. (The normal map, gap fill and tangents built first were removed later.)
- **Files:** `ToyArtworkBaker.cs`, `ArtworkCapture.shader`, `FragmentMeshBuilder.cs`.
- **Editor setup:** bake `Block_F`, `Block_0`, `Duck`, `Wagon`. Adjust outlines. Target sizes: duck 3.8 wide, wagon 4.4 × 2.3.
- **Deliverable:** five templates and a test scene.
- **Acceptance:** all three toys recognisable at phone size. A block on the duck's back or wagon visibly touches it. A stroke beside the duck's neck or wheels, outside the outline, cuts nothing.
- **Testing:** phone screenshot review; rotate a toy 180° and confirm light still comes from above.
- **Gate result:** the filled duck did not pass. It got a dented outline and the trimmed 3D model (see `duck-outline-plan.md`). After a 3D trial, the game then moved to 3D physics (Phase 4b).
- **Risks:** this is the main art risk; allow tuning time.
- **Effort:** Claude 15–20 min, you ~1 day.

### Phase 4b — Move to 3D physics (built; the go / no-go gate waits for the phone)

**Status (2026-12-22)**
- All six tasks are done. The tests pass.
- In Play Mode, with simulated touches: the centre cut cleared both halves off the close-set pegs, the three nape strokes gave their results, and a second cut on the wagon kept the first edge.
- Open: cutting by hand, the development build, and on the phone: feel, cut time, frame rate, cut edges at phone size and an interrupted touch.
- Nothing collects yet (Phase 6), so fallen pieces keep falling.


- **Objective:** the game cuts the toys' own models under 3D physics, with the cut rules the 2D version had.
- **Prerequisites:** the trial (done).
- **Tasks:**
  1. `MeshSlicer` with its tests **first**: stroke test, clip, grouping, area, guards.
  2. Cut-edge band.
  3. Rework `CuttableBody` and `PieceField`; connect them to `GameController` and `CutInput`.
  4. Move `Board`, `Peg`, `Ramp` and the physics materials to 3D.
  5. Wagon model tool and the toy prefab variants.
  6. Remove the 2D code, its tests and assets, and the trial.
- **Files:** `MeshSlicer.cs`, `CuttableBody.cs`, `PieceField.cs`, `SliceSettings.cs`, `MeshSlicerTests.cs`, the wagon tool.
- **Editor setup:** Read/Write on `cube_567890`; make the toy variants; swap 2D colliders for 3D; move the backdrop behind the toys; set the 3D collision matrix; rebuild `Game.unity`.
- **Deliverable:** `Game.unity` running on 3D physics, plus a development build.
- **Acceptance:**
  - Block, duck and wagon cut by hand, in the Editor and on a phone.
  - A stroke through the empty nape cuts nothing; one that stops in the nape cuts only the tail; one through the nape and head gives three pieces.
  - Every new cut edge is visible, and earlier ones stay.
  - A centre cut on close-set pegs clears both halves (Finding A).
- **Gate:** if centre cuts still jam, or cutting the duck stutters on the phone, stop and fix before Phase 5.
- **Risks:** 3D physics differs from the flat simulation behind Finding A.
- **Effort:** Claude ~20–30 min, you ~half a day.

### Phase 5 — Complete slicing system (built and checked in the Editor; phone check open)

**Status (2026-12-22)**
- Built: fragment pool with `PieceField.Clear()`, `LaserBeam`, `CutInput.Cancel()` for pause to call (Phase 6). 35 Edit Mode tests pass.
- `LaserBeam` is wired into `Game.unity`, and `Assets/Scenes/Stress.unity` holds 12 toys on a floor (not in the build list).
- In Play Mode, with simulated touches: preview, cut flash and grey fade showed; 60 random strokes filled the 48-piece budget and the pile came to rest within 12 s. One Editor GUI error appeared in the console, not from project code.
- Open: the same checks by hand and on a phone.
- Cut fragments kept creeping at Unity's sleep threshold of 0.005. It is now 0.05 (`SliceSettings`), and five random-cut piles came to rest within 2 s. Watch for a piece that freezes while only just starting to tip.
- Cut time over the 8 ms target: in a 48-piece pile in the Editor (Mac), strokes splitting 4–6 pieces took up to 17 ms, median 12 ms. Profile on the phone before optimising.
- Started before the Phase 4b phone gate was passed.

- **Objective:** robust multi-piece, repeated, bounded cutting.
- **Prerequisites:** Phase 4b gate passed.
- **Tasks:** fragment pool. Gesture cancel on pause. `LaserBeam` with outline, endpoint, flash and dim states. Phase 4b already built multi-piece strokes against a snapshot (new fragments wait for the next gesture), the guards and budget check, and cancel on focus loss or a second finger.
- **Files:** `PieceField.cs`, `CutInput.cs`, `LaserBeam.cs`, `MeshSlicerTests.cs`.
- **Editor setup:** assign beam materials and settings; a stress scene with 12 mixed toys.
- **Deliverable:** stress scene that survives aggressive slicing.
- **Acceptance:** one stroke through three toys splits all three. Every invalid gesture in the spec cuts nothing. The budget is never exceeded. Stacks of pieces come to rest without popping. No console errors after 200 random cuts.
- **Testing:** random-cut test, profiler check of cut time.
- **Risks:** colliders of neighbouring pieces overlap and push each other. Loose-part grouping joins parts that should separate.
- **Effort:** Claude 15–20 min, you 3–4 h.

### Phase 6 — Collection, scoring, game states (built and checked in the Editor; phone check open)

**Status (2026-12-22)**
- Built: `Level`, the game states, moves, progress, win, lose, retry, pause, and `PieceField.Load` / `Collect` / `IsSettled`. 44 Edit Mode tests pass, 9 of them level rules.
- The rule tests of 10.2 run in Edit Mode, stepping the rules and physics by hand.
- `Level_01.prefab` and temporary text and buttons are in `Game.unity`. In Play Mode, with simulated touches: win, Next, pause mid-fall, resume, Retry and lose all behaved, with no console errors. Lose needed the pegs moved to ±1.2 and one move, set for that run only.
- With no levels assigned, `GameController` cuts the scene's own toys without limit. `Stress.unity` uses this.
- Levels load under the `PieceField` object, so there is no `LevelRoot`.
- Open: playing by hand and on a phone. `Level` has no guide line or verified cuts yet (Phase 7).

- **Objective:** a complete rules loop on one level.
- **Prerequisites:** Phase 5.
- **Tasks:**
  - `Level` component and `PieceField.Load` / `Clear` / `Collect` / `IsSettled`.
  - `GameController` states, moves, win, lose, retry, pause.
  - Progress shows rounded down until the target is reached. Tolerance of 0.001 for a 100% goal.
  - **Settled** means every live piece is asleep or below 0.05 units/s and 5°/s for 1 s, with no collection in that second. After 12 s, end the level and log a warning.
- **Files:** `Level.cs`, `GameController.cs`, `PieceField.cs`, `LevelTests.cs`.
- **Editor setup:** build `Level_01.prefab`; add temporary text for moves and progress.
- **Deliverable:** Level 1 playable from start to win or retry.
- **Acceptance:** every row of the spec's state table holds. The last cut can still win while pieces fall. Slicing alone never changes progress. Ten retries give identical starts.
- **Testing:** sections 10.1 and 10.2 rule tests; cut a piece on the frame it crosses the line.
- **Risks:** pieces jittering without sleeping. Raise the sleep tolerance before loosening the settle rule.
- **Effort:** Claude 15–20 min, you 2–3 h.

### Phase 7 — Level authoring workflow (built and checked in the Editor; hand timing open)

**Status (2026-12-22)**
- Built: Scene view gizmos on `Level` (board outline, guide line, verified cuts, each toy's share, problems in red), `Level.FindProblems`, and tests that check and replay every prefab in `Assets/Prefabs/Levels`. 52 Edit Mode tests pass and 1 is skipped (the template has no verified cuts).
- Level 1 has its guide line and one verified cut. `Level_00_Template.prefab` is a copy of it with neither.
- A throwaway layout (duck on pegs at ±1.2 over a ramp) was built from the template, validated, played and deleted.
- In the Editor, each accepted cut of a level is logged with its coordinates, to copy into `Verified Cuts`.
- A replay lets the pile come to rest between cuts, so a route that cuts moving pieces cannot be recorded.
- Open: building a layout by hand in under 10 minutes, and playing Level 1 by touch.
- The guide line shows only in the Scene view. No phase draws it in the game yet, and Level 1 needs that.

- **Objective:** a new layout takes minutes and needs no code.
- **Prerequisites:** Phase 6.
- **Tasks:** `Level` gizmos (guide line, per-piece percentage, total). Validation for overlaps, missing templates, unreachable targets. A test that replays each level's verified cuts.
- **Files:** `Level.cs`, `LevelTests.cs`.
- **Editor setup:** create `Level_00_Template.prefab`.
- **Deliverable:** a second layout built only in prefab mode.
- **Acceptance:** you can build and play a new layout in under 10 minutes.
- **Testing:** author one throwaway level yourself.
- **Risks:** replay may differ between machines. Treat it as a check on your machine, not proof for all devices.
- **Effort:** Claude ~10 min, you 1–2 h.

### Phase 8 — Six levels (built and checked in the Editor; hand and phone play open)

**Status (2026-12-23)**
- Built: `Level_01` to `Level_06`, each with a verified route, assigned in order to `GameController` in `Game.unity`. Moves and targets are the spec's. All level tests pass.
- In Play Mode, with cuts requested from code: every recorded route won three times in a row, every level was also won by a second route, centred cuts on Level 2 jammed, and no toy moved more than 0.05 before the first cut.
- Changes to the starting layouts below:
  - Level 3: the shelf is 2.0 long, under the wagon's middle. One cut near the middle wins.
  - Level 4: the duck is tilted about 13° on two uneven pegs, or the blocks slide off its bridged back (Finding C). The ramps are 2.4 long.
  - Level 5: the toys start already jammed on the ramp, against the right wall.
  - Level 6: the wagon carries two blocks on a short shelf.
- Cuts made by hand will land differently. Replaying each route with every stroke nudged (up to 0.15 units and 2.5°), 24 times, won: Levels 1–3 24, Level 4 19, Level 5 20, Level 6 18.
- Level 4 can be won with one lucky stroke (5 of 88 tried).
- `Level.FindProblems` now measures the board limit with the collider: a turned toy's renderer bounds are larger than the toy.
- Edit Mode and Play Mode can differ: Level 2's first cut alone wins in Play Mode, and needs its second in the replay test.
- Added after the phase: the game draws a level's guide line, dashed, until the first cut (`LaserBeam.ShowGuide`). Only Level 1 has one.
- Open: playing each level by touch, on a phone.

- **Objective:** all six levels solvable, each teaching its lesson.
- **Prerequisites:** Phase 7.
- **Tasks:** build, tune and record a verified route for each level. Starting layouts:

| Level | Starting layout | Intended route | Cuts / target | Watch for |
|---|---|---|---|---|
| 1 First Cut | 3.0 block `A` on pegs at x ±0.5, y 8. Vertical guide | Centre cut, both halves tip outward | 3 / 100% | Side clearance ≥ 2 |
| 2 The Wedge | Duck on pegs at x ±1.2, y 8 | Centre cut jams; a shallow belly diagonal frees a wedge | 4 / 95% | Remaining duck must also clear |
| 3 Clear the Support | Wagon on an off-centre shelf, three number blocks over the open side | Cut the loaded end; the lightened rest tips off the other side | 4 / 90% | Finding B: the wagon is ~70% of the area |
| 4 Workshop Drop | Four small blocks on the duck's back, staggered ramps, centre peg | Drop blocks first, then split the duck | 6 / 90% | Gaps ≥ 1.4 for 1.1 blocks. **Blocks may slide off the bridged back (Finding C): try this layout early** |
| 5 Jam | Duck and 3.0 block above one ramp | Re-cut whichever piece wedges | 5 / 90% | The jam must happen reliably |
| 6 One Line | Duck and loaded wagon on separate supports, diagonal alignment | One diagonal splits both | 5 / 95% | The diagonal must be visible to players |

- **Files:** six level prefabs. Code only if a bug appears.
- **Editor setup:** all layout work, plus assigning the list to `GameController`.
- **Deliverable:** six levels, each with a recorded route.
- **Acceptance:** each level is solved three times in a row by its route, and once by a different route. No stack moves during the ready settle.
- **Testing:** replay tests plus manual play on the device.
- **Risks:** the largest tuning effort. Adjust supports and gaps before moves or targets.
- **Effort:** Claude ~10 min plus fixes, you 2–3 days.

### Phase 9 — HUD and panels

**Status (2026-12-23)**
- Built: `HudView`, `PanelsView` and `SafeArea`, in `Game.unity` in place of the temporary text and buttons. Layer Lab variants are in `Assets/Prefabs/UI`. The canvas is 1080 × 1920 with Expand.
- In Play Mode, with clicks sent through the UI raycasts: all six levels were won by their routes and Next pressed, ending back on Level 1. Pause during a drag cut nothing; Resume, Retry and the fail panel worked. 62 Edit Mode tests pass and 1 is skipped.
- On Device Simulator phones with cutouts, the HUD stayed inside the safe area and clear of the board and collector.
- Open: playing by touch and on a phone.

- **Objective:** finished interface within the spec's scope.
- **Prerequisites:** Phase 6. Can run alongside Phase 8.
- **Tasks:** `HudView`: moves, level number, pause, progress bar with a target marker below 100%, "Collecting…" status. `PanelsView`: pause (Resume, Retry), success (Next), fail (percentage, Retry). After Level 6, Next returns to Level 1. Update text only when a value changes.
- **Files:** `HudView.cs`, `PanelsView.cs`, `GameController.cs`.
- **Editor setup:** canvas at 1080 × 1920 reference, safe area container, Layer Lab variants from section 6. Replace the temporary text.
- **Deliverable:** full play from Level 1 to 6 with no debug UI.
- **Acceptance:** touches on HUD controls never cut. Everything stays inside the safe area at all three ratios. The board's bottom route is visible above the HUD.
- **Testing:** Device Simulator with notch devices; pause mid-drag.
- **Risks:** Layer Lab sprites sized for landscape. Resize variants, not sources.
- **Effort:** Claude ~15 min, you 4–6 h.

### Phase 10 — Feedback and polish

**Status (2026-12-23)**
- Built in code: `BoardEffects` (cut sparks, collector glow and burst that grow with landings in quick succession, success burst), a gliding progress bar, a percentage tick, and a 0.9 s wait before the success panel. The cut flash and failed-cut dim date from Phase 5.
- In Play Mode, with temporary particle systems and code-requested cuts on Level 1: sparks and bursts were emitted, the panel waited, leaving during the wait showed no panel, and a new level cleared the particles. 62 Edit Mode tests pass and 1 is skipped.
- In the Editor: `CutSparks`, `CollectBurst` and `CollectorGlow` are under `Effects` in `Game.unity`, wired to `BoardEffects` on `GameController`. The four tools are under `Scenery` in `Board.prefab`, in the strip between the collector and the progress bar, as the side frame is too narrow. Checked in Game view captures of Level 1.
- Haptics is not built.
- Open: how it all looks over the duck and wagon, and on a phone.

- **Objective:** cuts and collections feel good without sound.
- **Prerequisites:** Phases 8 and 9.
- **Tasks:** cut flash and spark burst; collector highlight and particles, stronger when many pieces land together; progress tick; success beat before the panel; failed-cut dim. Optional: `Haptics` light tap using native calls (no package).
- **Files:** `BoardEffects.cs`, `LaserBeam.cs`, `HudView.cs`, optionally `Haptics.cs` and a small iOS plugin.
- **Editor setup:** particle prefabs using the toys' colours; place scenery on the frame.
- **Deliverable:** presentation-ready build.
- **Acceptance:** beam and cut faces are readable over all three toys on the phone. The game remains fully readable with particles off.
- **Testing:** view on the device at arm's length, in bright light.
- **Risks:** over-polishing. Haptics is the first thing to drop.
- **Effort:** Claude 15–20 min, you ~1 day.

### Phase 11 — Optimisation, testing, mobile validation

- **Objective:** meet the acceptance criteria on the target phone.
- **Prerequisites:** all earlier phases.
- **Tasks:** profile the busiest level; fix only measured problems; run the full checklist; record device, peak piece count and frame times; prepare the playtest sheet from spec section 9.
- **Files:** fixes only.
- **Editor setup:** non-development IL2CPP ARM64 build.
- **Deliverable:** playtest build and a one-page result note.
- **Acceptance:** section 13.
- **Testing:** section 10.
- **Risks:** thermal throttling. Test a 10-minute session, not only a cold start.
- **Effort:** Claude varies with findings, you 1–1.5 days.

---

## 10. Testing and validation strategy

Your conventions say tests only on request; this brief requests them. All automated tests go in `Assets/Tests/Editor/`. Run them in the open Editor through the Test Runner or the Unity CLI.

### 10.1 Edit Mode tests

| Area | Cases |
|---|---|
| Stroke test | Centre, diagonal, through a vertex, partial, tangent, miss, starting inside, empty air in a dent |
| Clipping | Surface area of both sides sums to the parent's within 0.01%, over 1,000 random cuts of each toy |
| Grouping | Eyes and beak stay with the head; head and tail separate |
| Guards | Below area or width: left uncut |
| Repeated cuts | 10 cuts in a row: cut edges kept, UVs stay on the original surface |
| Contributions | Sum exactly preserved through splits and collection |
| Motion | Linear momentum equal before and after for a spinning, moving piece |
| Level data | Every level has moves, a reachable target, toys and no overlaps |
| Solvability | Verified cuts replayed in a stepped physics scene reach the target |

### 10.2 Play Mode tests

These use `[UnityTest]` with `EnterPlayMode` from the Editor test assembly, since a separate Play Mode assembly would require asmdefs.

- One stroke across two pieces costs exactly one move; an empty stroke costs none.
- Win during play, win while settling, lose after settling.
- Pause freezes pieces and discards the gesture; resume keeps progress.
- Retry restores layout, moves and zero progress, with no leftover fragments.
- A piece cut near the line scores once.

### 10.3 Manual checks

- **Readability:** toys, letters, cut edges and beam on a real phone.
- **Ratios:** 9:16, 9:19.5, 9:21, one device with a notch.
- **Touch:** second finger, notification shade mid-drag, app switch mid-drag, drag starting on a button.
- **Physics feel:** jams are understandable, no jitter, no popping after cuts.
- **Alternative solutions:** each level by a route other than the recorded one.

### 10.4 Performance

| Metric | Target | How |
|---|---|---|
| Frame time, busiest cascade | ≤ 16.6 ms at the 95th percentile | Profiler on device, development build |
| Physics per step | ≤ 3 ms | Profiler |
| Largest stroke | ≤ 8 ms | Profiler marker around `Cut` |
| Managed allocation while playing | 0 B per frame; record the amount per cut | Profiler GC column |
| Peak live pieces | ≤ 48 | On-screen count in development builds |

---

## 11. Technical risks and mitigation

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| Halves arch and jam where a cut should clear | High | High | Layout rule in Finding A, low hardware friction, Phase 4b gate |
| Convex colliders: blocks rest on empty air or slide off the duck | High | High | Try Level 4 early; give a piece several convex colliders |
| Cutting is too slow on the phone | Medium | High | Measure in Phase 4b; `MeshData` or jobs only if needed |
| Neighbouring colliders overlap and pieces pop | Medium | Medium | Cap the push-out speed |
| Loose-part grouping joins parts that should separate | Medium | Medium | Parts are grouped by triangles touching in the camera view, not bounding boxes; lower the touch distance |
| Level tuning overruns | High | Medium | Percentages in the Scene view, replay tests, adjust supports first |
| Level 3 or 6 cannot reach target because the wagon dominates area | Medium | High | Plan the wagon's route first |
| Pile never settles | Medium | Medium | Settle rule plus 12 s limit with a warning |
| Cancelled touch fires a cut | Medium | Medium | Clear on focus loss; device test in Phase 4b |
| Phone misses 60 fps | Low | Medium | Reduce MSAA, then shadows, then budget |
| Low friction makes stacks slide | Medium | Medium | Toy-to-toy friction is separate; flat supports |
| Repo made public with paid assets inside | Low | High | Keep it private |

---

## 12. Estimated timeline

| Phase | Claude (writing and compiling) | You (Editor, tuning, device) |
|---|---|---|
| 1 Setup | ~5 min | ~1 h |
| 2 Board and camera | ~10 min | 3–4 h |
| 3 Slicing proof | 20–30 min | ~1 day |
| 4 Toys | 15–20 min | ~1 day |
| 4b Move to 3D | ~20–30 min | ~half a day |
| 5 Full slicing | 15–20 min | 3–4 h |
| 6 Rules and states | 15–20 min | 2–3 h |
| 7 Authoring | ~10 min | 1–2 h |
| 8 Six levels | ~10 min plus fixes | 2–3 days |
| 9 UI | ~15 min | 4–6 h |
| 10 Polish | 15–20 min | ~1 day |
| 11 Validation | depends on findings | 1–1.5 days |
| **Total** | **roughly 3–3.5 h plus fixes** | **roughly 8.5–11.5 working days** |

The hands-on work sets the schedule, mainly toy art and level tuning. The spec's 8–10 days assumes two developers. If time runs short, cut in this order: haptics, scenery, extra block faces, particles. Never cut the Phase 4b gate. Phases 1–4 are done, and 4b apart from its phone gate.

---

## 13. Definition of done

- Every acceptance criterion in section 9 of `laser-slice-prototype.md` passes on the target phone, with the agreed changes: Level 1's supports, no audio, and convex colliders that bridge dents.
- All six levels are completed within their move budget by a recorded route.
- All Edit Mode and Play Mode tests pass; the console is clean through a full playthrough.
- Performance targets in 10.4 are met, with device name and peak piece count recorded.
- `Assets/Layer Lab` shows no changes in git, and `Assets/Low-Poly_Mega_Pack` only the Read/Write settings.
- `.claude/hooks/check-conventions.sh` reports nothing.
- Nothing outside the spec's scope was added.

---

## 14. Implementation checklist

**Setup and foundation**
- [ ] Plan saved in the repo; TMP Essentials imported; player, time and layer settings applied
- [ ] Board fits three ratios; pegs, ramps and physics materials work
- [ ] Mobile URP asset adjusted

**Move to 3D (gate)**
- [x] Trial: the duck and letter block cut under 3D physics
- [x] `MeshSlicer` tests pass
- [x] Cut edges visible in the Editor
- [x] Board, pegs, ramps and materials in 3D
- [ ] Block, duck and wagon cut and re-cut on a phone
- [x] Arch finding confirmed in 3D physics
- [x] 2D code and the trial removed
- [ ] **Go / no-go decided**

**Full slicing**
- [ ] Duck and wagon read well at phone size
- [ ] Multi-piece strokes, guards, pool and budget work
- [ ] Cut time measured on the phone

**Game**
- [ ] States, scoring, settle, pause and retry pass tests
- [ ] Authoring gizmos and level validation in place
- [x] Six levels built, each with a verified route
- [ ] HUD and panels finished with Layer Lab variants

**Finish**
- [ ] Visual feedback, scenery, optional haptics
- [ ] Device profiling recorded
- [ ] Full manual checklist done
- [ ] Playtest build ready

---

## Verification

- **Per phase:** run `/check-unity`, then the Edit Mode tests, then that phase's acceptance list in Play Mode.
- **End to end:** install the release build on the target phone, play Levels 1–6 using the recorded routes, retry each level once, pause during a cascade, and compare the result with section 13.

**Next step:** close the Phase 4b gate (cut by hand, development build, phone check), then Phase 5.
