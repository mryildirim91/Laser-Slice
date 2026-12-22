# Laser Slice: implementation plan

## Context

The repo holds a design spec (`laser-slice-prototype.md`), coding conventions, two asset packs and an empty URP project. No game code exists. This plan takes it to the six-level playable prototype, one phase per Claude Code session, without re-auditing the project each time.

Slicing is the main technical risk, so it gets proven on one block, on a phone, before the rest is built. The audit also found issues the spec does not anticipate: centre cuts can lock into an arch, the wagon has no wide flat top, and TextMeshPro resources are missing. The plan handles each one.

**How to read this:** **[V]** means verified in the project during planning. **[S]** means shown by my offline simulation, still to be confirmed in Unity. **[R]** means recommendation. Unmarked instructions are recommendations.

**Decisions you made during planning**
- Level 1 balances the block on **two close-set pegs**, so both halves tip outward. This replaces "bridges a single opening".
- **No audio in the first build.** This departs from the spec's section 7. Visual feedback and optional haptics carry the feel.

---

## 1. Project audit and current state

### Project [V]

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

Every pack prefab is a root plus one child carrying `MeshFilter`, `MeshRenderer`, 3D `Rigidbody` and convex `MeshCollider`. All use one material, `Atlas_Warcool_v2` (URP Simple Lit, 2048² palette atlas, 0.1 emission). Meshes are not Read/Write enabled, but Editor code can read them.

| Toy | Verts / tris | Silhouette ÷ convex hull | Finding |
|---|---|---|---|
| `cube_ABCDFE`, `cube_567890` | 326/206, 308/195 | 0.97 | Nearly ideal. Letters are geometry coloured through the atlas |
| `duckRubber` (view from +X) | 418/502 | **0.89** | Works. Gaps are the nape/tail and under the bill. Smooth-shaded, not faceted |
| `trainTrailer_1` (view from +X) | 484/380 | **0.65** | Couplers stick out both ends, two studs sit on top, and the body is nearly square (0.31 × 0.29). **There is no wide flat top** |

- **Wagon fix:** no wagon vertices lie within 0.02 of the mid-plane, so pushing the two halves apart at bake time lengthens the body without distorting the wheels.
- **Block faces confirmed upright:** `F` seen from +Z, `A` seen from +Y with screen-up = -Z, `0` seen from +Z. Other faces are rotated in the mesh, so the bake needs a roll setting.

---

## 2. Technical feasibility assessment

**Verdict: feasible with the spec's approach, plus the amendments below.** Clipping flat outlines is simple and cheap. The difficulty is in art preparation and level geometry, not the algorithm.

### Finding A: centre cuts can lock into an arch [S]

When two halves tip *toward* each other, their top corners meet and they hold each other up. I tested a 3 × 3 block with a small Python rigid-body solver (not Box2D):

| Support | Result |
|---|---|
| Flat ledges, opening 60–87% of block width | A centre cut never cleared both halves, even at friction 0.02–0.05 |
| Pegs outside each half's centre of mass | A centre cut left both halves stuck, except in a few sharp-cornered runs at friction 0.05 |
| Extra "push apart" impulse after the cut | No help, often worse |
| **Two pegs at ±1/6 of block width or closer** | **Both halves cleared for all 7 cuts tried, at friction 0.05, 0.15 and 0.3** |

**Layout rule:** put supports *inside* each half's centre of mass when a cut should clear, and *outside* when it should jam. Level 1 uses the first. Level 2 uses the second, which is exactly the "centred cut versus diagonal" lesson the spec wants. Confirm in Box2D in Phase 3.

### Finding B: area scoring makes the big toy matter most

A 4.4 × 2.3 wagon is roughly 70% of Level 3's material even with three small blocks on it. Freeing the blocks alone can never reach 90%. Every layout needs a planned route for the large toy as well.

### Assumptions still to validate

| Assumption | Where |
|---|---|
| Box2D reproduces the arch and peg results | Phase 3 gate |
| Outlines of 9+ vertices (split into several shapes) do not snag at internal seams | Phase 5 |
| The duck and wagon read well at phone size (not checked yet) | Phase 4 gate |
| 2D physics can be stepped in an Editor preview scene for tests | Phase 3; fallback is Play Mode |
| Cancelled touches do not arrive as a normal release | Phase 3 on device |
| 60 fps on the chosen Android phone (**you need to name the device**) | Phases 3 and 11 |

---

## 3. Key technical decisions and rationale

| # | Decision | Why |
|---|---|---|
| 1 | **Show the trimmed 3D model**, with physics on a flat 2D outline (changed after Phase 4: the baked picture left a fringe around toys). Each piece is rebuilt from its outline and the original model | See comparison below |
| 2 | **Use the pack's own material** on the trimmed model, so pieces are lit like the original toys | Lighting stays correct as pieces rotate, with nothing extra to bake |
| 3 | **Outlines follow the silhouette, dents included** (changed after Phase 4, see `duck-outline-plan.md`). A traced outline is pushed out just far enough to hold the whole model, and nothing is filled in | A filled convex duck showed yellow wedges and supported blocks on empty air |
| 4 | Vertices always stay in the **original toy's local space** | The model is trimmed where it sits, so it cannot drift over repeated cuts |
| 5 | On a cut, the parent object becomes child A; child B comes from a pool | One pooled object per split, no destroy churn, no leftover duplicate |
| 6 | Cut and collection run in **one `FixedUpdate`, collect first, then cut** | Gives the fixed order the spec asks for |
| 7 | Collection is a **position check only**, no trigger | `centre of mass.y < line` cannot be tunnelled through and cannot fire twice |
| 8 | **A level is a prefab** with a `Level` component | You see the real layout while editing. Retry = destroy and re-instantiate. Replaces a ScriptableObject that would mirror transforms by hand |
| 9 | Gestures through uGUI pointer events on a full-screen panel **behind** the HUD | One path for mouse and touch. HUD touches are excluded by draw order; pointer id rejects a second finger |
| 10 | Pause with `Time.timeScale = 0` | Stops physics and `FixedUpdate` together |
| 11 | Fixed step **1/60**, interpolation on, max timestep 0.1 | Matches 60 fps and avoids catch-up spirals |
| 12 | Hardware friction 0.05 with combine mode `Minimum`, toy-to-toy 0.4 | Pieces slide off ramps but stacks hold. The default combine would average these up |
| 13 | **No asmdefs, no DI container, no event bus** | Per conventions |
| 14 | No saved progress. A launch starts at Level 1 | Not in the spec |

### Slicing approach compared

| | Baked art + outline (first choice, replaced) | Trimmed 3D model + outline (chosen) |
|---|---|---|
| Look under a straight-on orthographic camera | Same, once normals are baked | Same as the source toy |
| Work per cut | ~10-vertex polygon | 200–500 model triangles trimmed for each new piece |
| Repeated cuts | Exact, no accumulated error | Same: each piece is trimmed from the original model again |
| Gaps in the silhouette | Filled in the bake, which showed as a fringe | None: only the model is drawn |
| Cost | A bake tool, ~1024² textures | Read/Write mesh copies, more runtime code |
| Spec | Matched the first spec | Spec updated |

The baked picture was built first and left a fringe where the outline was wider than the toy, so pieces now show the trimmed model. Physics, scoring and tests did not change.

**3D physics trial (not adopted; the plan still uses 2D physics).** The pack's duck and letter block were cut under 3D physics locked to the board plane, on branch `trial-3d-physics` (`Physics3DTest.unity`, `Trial3DCutter.cs`, Read/Write on for those two models).

- Cuts worked. Loose parts were told apart by their bounding boxes, and one cut through the duck took about 7 ms in the Editor on a Mac.
- The collision shape did not match the picture. The pack's duck collides with its own 76-triangle mesh, which at 3.8 wide sits 0.5–0.8 above the nape. A moving 3D body needs convex colliders, so cut pieces lose dents too.
- Left out of the trial: cutting only the stretches a stroke reaches (it had to pass through every part), cut-edge lines, and weights by size.
- Not tested: dragging by hand, or a phone.

---

## 4. Recommended architecture

Fifteen small runtime classes, all concrete. No interfaces: nothing has two implementations.

### Classes

| Class (namespace `LaserSlice.*`) | Type | Responsibility |
|---|---|---|
| `Gameplay.GameController` | MonoBehaviour | Level list, state, moves, progress, win/lose. Owns the one `FixedUpdate`. Calls HUD and effects directly |
| `Gameplay.PieceField` | MonoBehaviour | Owns live pieces and the pool. `Load`, `Cut`, `Collect`, `IsSettled`, `Clear` |
| `Gameplay.CuttableBody` | MonoBehaviour | One piece: outline, cut-edge flags, contribution, Rigidbody2D, PolygonCollider2D, mesh |
| `Gameplay.PolygonSlicer` | static | Pure maths: clip, segment test, area, centroid, minimum width |
| `Gameplay.FragmentMeshBuilder` | plain class | Fills a mesh from outline and flags using reused lists |
| `Gameplay.CuttableTemplate` | ScriptableObject | Outline, model copy, model material, cut-edge material |
| `Gameplay.SliceSettings` | ScriptableObject | Tuning values: guards, budget, settle times |
| `Gameplay.Level` | MonoBehaviour on prefab root | Moves, target, optional guide line, verified cuts |
| `Gameplay.CutInput` | MonoBehaviour | Pointer events to a board-space segment |
| `Gameplay.LaserBeam` | MonoBehaviour | Preview, cut flash, failed-cut dim |
| `Gameplay.BoardCamera` | MonoBehaviour | Fits the board to any portrait ratio |
| `Gameplay.BoardEffects` | MonoBehaviour | Pooled particles, collector highlight |
| `UI.HudView`, `UI.PanelsView` | MonoBehaviour | Display and button wiring only |
| `Services.Haptics` | static | Optional light tap, Phase 10 |
| `Editor.ToyArtworkBaker` | Editor tool | Saves a readable model copy and the outline |

### Data ownership and lifecycle

- **Templates and settings:** read-only assets. Runtime never writes to them.
- **Level instance:** created by `PieceField.Load`, destroyed on retry or next.
- **Pieces:** `PieceField` is the only owner. Authored pieces live in the level instance; pooled fragments are returned on clear.
- **Meshes:** each `CuttableBody` owns one dynamic mesh, reused for life, destroyed in `OnDestroy`.
- **Score:** each piece holds a contribution (its share of the level's starting area). `GameController` holds the collected sum.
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

Level_0N.prefab              CuttableBody.prefab
├─ (Level)                   ├─ (Rigidbody2D, PolygonCollider2D, CuttableBody)
├─ Hardware (pegs, ramps)    └─ Visual (MeshFilter, MeshRenderer)
└─ Pieces (CuttableBody × n)
```

### Layers

`Piece` and `Hardware`. Piece–Piece and Piece–Hardware collide; everything else is off. Particles have no collision.

### Editor tooling

1. `ToyArtworkBaker`: required.
2. Level gizmos on `Level`: guide line and each piece's **percentage of the total**, so Finding B is visible while authoring.

No custom level editor. Prefab mode does that job.

---

## 5. Folder and file structure

```text
Assets/
├─ Scenes/Game.unity
├─ Scripts/
│   ├─ Gameplay/   (12 files above)
│   ├─ UI/         HudView.cs, PanelsView.cs
│   ├─ Services/   Haptics.cs
│   └─ Editor/     ToyArtworkBaker.cs          → LaserSlice.Editor
├─ Shaders/        ArtworkCapture.shader       (Editor bake only)
├─ Art/
│   ├─ Toys/<Template>/   colour PNG, normal PNG, material, template asset
│   ├─ Hardware/          ramp, peg and board meshes and materials
│   └─ Effects/
├─ Prefabs/        CuttableBody, Peg, Ramp, Board, UI/
│   └─ Levels/     Level_01 … Level_06
├─ Settings/       SliceSettings.asset, PhysicsMaterial2D ×2
└─ Tests/Editor/   PolygonSlicerTests, FragmentTests, LevelTests, PlayModeFlowTests
```

- **Assemblies:** none added. Runtime goes to `Assembly-CSharp`, `Editor` folders to `Assembly-CSharp-Editor`, which already references the test framework [V].
- Inside `LaserSlice.Editor`, write `UnityEditor.Editor` in full to avoid a name clash.
- `Core/` is not created: there is nothing to put in it.

---

## 6. Asset integration strategy

Third-party folders stay untouched. Paths below are under `Assets/Low-Poly_Mega_Pack/Prefabs/`.

| Gameplay role | Asset | Path | Changes | Preparation | Custom geometry? |
|---|---|---|---|---|---|
| Block, letters | `cube_ABCDFE` | `Toys-Low_Poly_Big_Pack/cube_ABCDFE.prefab` | Front view only | Bake `A` (+Y) and `F` (+Z) | Runtime outline: square, small chamfers |
| Block, numbers | `cube_567890` | `Toys-Low_Poly_Big_Pack/cube_567890.prefab` | Front view only | Bake `0` (+Z), plus one more face if wanted | Same outline as letters |
| Duck | `duckRubber` | `Toys-Low_Poly_Big_Pack/duckRubber.prefab` | Real shape, nape and under-bill dents kept | Bake from +X, outline traced, ≤ 20 corners | Runtime outline |
| Wagon | `trainTrailer_1` | `Toys-Low_Poly_Big_Pack/trainTrailer_1.prefab` | Lengthen midspan, crop couplers and studs | Bake from +X, flat-topped outline | Runtime outline |
| Peg face | `bolt` | `Tools-Low_Poly_Big_Pack/bolt.prefab` | Visual child only, rotate head to camera | Nested in `Peg` prefab | Peg disc: yes |
| Ramp ends | `hex_nut` | `Tools-Low_Poly_Big_Pack/hex_nut.prefab` | Visual child only | Nested in `Ramp` prefab | Ramp bar: yes |
| Scenery | `wooden_toolbox`, `hammer`, `paint_brush`, `cable_reel` | `Tools-Low_Poly_Big_Pack/<name>.prefab` | Visual child only, on the frame | Placed in `Board` prefab | No |
| Board, frame, collector | none | n/a | n/a | Simple boxes, muted cool material | Yes |

- **3D physics:** for hardware and scenery, make new prefabs that reference the pack **mesh and material** directly. Prefab variants would carry the 3D `Rigidbody` and `MeshCollider` along.
- **Colour:** the toys are warm (red, orange, yellow, purple). Use a muted blue-grey board and dark slate hardware.
- **Cut face:** start with pale cream plus a thin dark outer line, since cream alone is weak against yellow. One colour per template.
- **Size:** `CuttableBody` has a size value that scales the template outline, so one block template serves large and small blocks. Transform scale always stays 1.

### Bake process (`ToyArtworkBaker`)

1. Copy the source mesh in memory. Apply view direction, roll and the wagon's midspan stretch.
2. Make the outline: a chamfered square for blocks. For other toys, draw the silhouette with `ArtworkCapture.shader`, trace it and simplify it to the corner limit, then push each edge out until the whole model fits inside, so trimming never shaves the toy. You can edit the points on a `PolygonCollider2D` and copy them back.
3. Report an error if the outline crosses itself or has zero area.
4. Save the mesh copy and the template under `Assets/Art/Toys/`. Pieces show the model trimmed to their outlines, with the pack's own material.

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
    D --> E{Both ends outside and<br/>passes through somewhere?}
    E -- no --> D
    E -- yes --> F{Both fragments pass<br/>area and width guards?}
    F -- no --> D
    F -- yes --> G{Fragment budget left?}
    G -- no --> D
    G -- yes --> H[Split: parent becomes A, pool gives B]
    H --> D
    D -- done --> I{Anything split?}
    I -- yes --> J[Spend one move, flash]
    I -- no --> K[Dim line, no cost]
    J --> L[Physics step]
    K --> L
```

### Steps for one piece

1. **To local space.** Convert the segment using `Rigidbody2D.position` and `rotation`, not the interpolated Transform.
2. **Segment test.** Both ends of the segment must be outside the outline. Every stretch of the line inside the outline that the segment covers is one cut. This rejects partial strokes, misses and tangents together.
3. **Avoid corners.** While any corner is within 0.005 of the cut line, shift the line by 0.01. Nothing then lies on the line, and no two points of a piece end up closer than 0.005.
4. **Trace** the pieces: walk round the outline and jump along each cut. New edges are flagged cut; edges split by the cut keep their flag.
5. **Count.** A dented piece can give three or more pieces from one stroke.
6. **Guards.** A cut that would leave a piece with area below the minimum, or minimum width below the limit, is left out, and the stroke's other cuts still happen. Width is measured round the piece's convex hull.
7. **Contribution.** A gets `parent × areaA / (areaA + areaB)`. B gets `parent − A`, so the sum is exact.
8. **Mass** = area × density. Unity derives centre of mass and inertia from the collider.
9. **Motion.** Read the parent's angular velocity and its point velocity at each child's centre of mass *before* changing anything. This conserves linear and angular momentum. No separating impulse (Finding A).
10. **Collider.** `SetPath(0, List<Vector2>)`, the same outline the mesh is trimmed to.

### Fragment mesh

| Part | Geometry | Texture |
|---|---|---|
| Body | The model's triangles trimmed to the ear-clipped outline | The pack's atlas material |
| Cut edges | The trimmed triangles next to each cut edge, lifted slightly toward the camera | `CutEdge` material, shared by all toys |

Earlier cut edges stay visible because flags persist.

### Starting values (`SliceSettings`)

| Value | Start | Value | Start |
|---|---|---|---|
| Minimum fragment area | 0.08 | Cut-edge band | 0.08 |
| Minimum fragment width | 0.18 | Piece depth | 0.5 |
| Live piece budget | 48 | Minimum drag | 3% of screen width |

For scale: a small block is 1.1 wide with an area of 1.21.

### Allocation and speed

- Reused `List<Vector2>` and `List<bool>` buffers. No LINQ, no arrays created per cut.
- Meshes marked dynamic and refilled through list overloads. Pool pre-warmed at load.
- Cuts are rare events, so no Jobs or Burst. Target under 2 ms for a stroke that splits 8 pieces.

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
    PieceField --> PolygonSlicer
    CuttableBody --> FragmentMeshBuilder
    FragmentMeshBuilder --> PolygonSlicer
    CuttableBody --> CuttableTemplate
    PieceField --> SliceSettings
    PanelsView -->|buttons| GameController
    ToyArtworkBaker -.->|Editor only| CuttableTemplate
```

`PolygonSlicer` depends on nothing, which makes it fully testable. References are assigned in the inspector and checked once in `Awake`.

---

## 9. Detailed implementation phases

**Working method for every phase**
- Claude writes scripts and compiles with `/check-unity`. **You do the Editor steps**, as your conventions require, unless you ask Claude to.
- Each phase ends compiled, with a clean console and existing tests passing.
- "Claude" times cover writing and compiling. "You" times are rough guesses for Editor work, tuning and device checks.

### Phase 0 — Audit and validation: done

Covered by sections 1–2. Before Phase 3, choose the target Android phone.

### Phase 1 — Project setup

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

### Phase 2 — Board, camera, physics foundation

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

### Phase 3 — Slicing proof of concept (go / no-go gate)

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

### Phase 4 — Low-poly toy integration

- **Objective:** duck and wagon are recognisable and honest about their shape.
- **Prerequisites:** Phase 3 gate passed.
- **Tasks:** baker adds midspan stretch, cropping, silhouette tracing and the model copy. Mesh builder trims the model. (The normal map, gap fill and tangents built first were removed later.)
- **Files:** `ToyArtworkBaker.cs`, `ArtworkCapture.shader`, `FragmentMeshBuilder.cs`.
- **Editor setup:** bake `Block_F`, `Block_0`, `Duck`, `Wagon`. Adjust outlines. Target sizes: duck 3.8 wide, wagon 4.4 × 2.3.
- **Deliverable:** five templates and a test scene.
- **Acceptance:** all three toys recognisable at phone size. A block on the duck's back or wagon visibly touches it. A stroke beside the duck's neck or wheels, outside the outline, cuts nothing.
- **Testing:** phone screenshot review; rotate a toy 180° and confirm light still comes from above.
- **Gate result:** the filled duck did not pass. It got a dented outline and the trimmed 3D model instead (see `duck-outline-plan.md`).
- **Risks:** this is the main art risk; allow tuning time.
- **Effort:** Claude 15–20 min, you ~1 day.

### Phase 5 — Complete slicing system

- **Objective:** robust multi-piece, repeated, bounded cutting.
- **Prerequisites:** Phase 4.
- **Tasks:** multi-piece strokes against a snapshot, so new fragments wait for the next gesture. Pool, budget and guards. Gesture cancel on focus loss, pause or second finger. `LaserBeam` with outline, endpoint, flash and dim states.
- **Files:** `PieceField.cs`, `CutInput.cs`, `LaserBeam.cs`, `FragmentTests.cs`.
- **Editor setup:** assign beam materials and settings; a stress scene with 12 mixed toys.
- **Deliverable:** stress scene that survives aggressive slicing.
- **Acceptance:** one stroke through three toys splits all three. Every invalid gesture in the spec cuts nothing. The budget is never exceeded. No console errors after 200 random cuts.
- **Testing:** random-cut test, profiler check for zero managed allocation per cut after warm-up.
- **Risks:** seam snags on outlines above 8 vertices. Fallback: give the duck fewer corners.
- **Effort:** Claude 15–20 min, you 3–4 h.

### Phase 6 — Collection, scoring, game states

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

### Phase 7 — Level authoring workflow

- **Objective:** a new layout takes minutes and needs no code.
- **Prerequisites:** Phase 6.
- **Tasks:** `Level` gizmos (guide line, per-piece percentage, total). Validation for overlaps, missing templates, unreachable targets. A test that replays each level's verified cuts.
- **Files:** `Level.cs`, `CuttableBody.cs` (editor preview mesh), `LevelTests.cs`.
- **Editor setup:** create `Level_00_Template.prefab`.
- **Deliverable:** a second layout built only in prefab mode.
- **Acceptance:** you can build and play a new layout in under 10 minutes.
- **Testing:** author one throwaway level yourself.
- **Risks:** replay may differ between machines. Treat it as a check on your machine, not proof for all devices.
- **Effort:** Claude ~10 min, you 1–2 h.

### Phase 8 — Six levels

- **Objective:** all six levels solvable, each teaching its lesson.
- **Prerequisites:** Phase 7.
- **Tasks:** build, tune and record a verified route for each level. Starting layouts:

| Level | Starting layout | Intended route | Cuts / target | Watch for |
|---|---|---|---|---|
| 1 First Cut | 3.0 block `A` on pegs at x ±0.5, y 8. Vertical guide | Centre cut, both halves tip outward | 3 / 100% | Side clearance ≥ 2 |
| 2 The Wedge | Duck on pegs at x ±1.2, y 8 | Centre cut jams; a shallow belly diagonal frees a wedge | 4 / 95% | Remaining duck must also clear |
| 3 Clear the Support | Wagon on an off-centre shelf, three number blocks over the open side | Cut the loaded end; the lightened rest tips off the other side | 4 / 90% | Finding B: the wagon is ~70% of the area |
| 4 Workshop Drop | Four small blocks on the duck's back, staggered ramps, centre peg | Drop blocks first, then split the duck | 6 / 90% | Gaps ≥ 1.4 for 1.1 blocks |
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
| Slicing | Centre, diagonal, through a vertex, along an edge, near-parallel to an edge |
| Area | Children sum to the parent within 0.01%, over 1,000 random cuts of each outline |
| Validity | Outlines never cross themselves, consistent winding, no points closer than the merge distance |
| Invalid cuts | Partial, tangent, miss, starting inside, below area or width guard |
| Repeated cuts | 10 cuts in a row: flags kept, UVs unchanged for the same local point |
| Contributions | Sum exactly preserved through splits and collection |
| Motion | Linear and angular momentum equal before and after for a spinning, moving piece |
| Sync | Collider points equal the outline, and the trimmed model's front area equals the outline's area |
| Level data | Every level has moves, a reachable target, templates and no overlaps |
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
| Largest stroke | ≤ 2 ms | Profiler marker around `Cut` |
| Managed allocation while playing | 0 B per frame; 0 B per cut after warm-up | Profiler GC column |
| Peak live pieces | ≤ 48 | On-screen count in development builds |

---

## 11. Technical risks and mitigation

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| Halves arch and jam where a cut should clear | High | High | Layout rule in Finding A, low hardware friction, Phase 3 gate |
| Pieces hook into each other through dents and jam | Medium | Medium | Play the duck levels early; smooth the outline if jams feel unfair |
| Level tuning overruns | High | Medium | Percentages in the Scene view, replay tests, adjust supports first |
| Level 3 or 6 cannot reach target because the wagon dominates area | Medium | High | Plan the wagon's route first |
| Collider and visual drift apart | Low | High | One outline drives both; sync test |
| Seams on 9+ vertex outlines catch on pegs | Medium | Medium | Use fewer corners |
| Pile never settles | Medium | Medium | Settle rule plus 12 s limit with a warning |
| Cancelled touch fires a cut | Medium | Medium | Clear on focus loss; device test in Phase 3 |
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
| 5 Full slicing | 15–20 min | 3–4 h |
| 6 Rules and states | 15–20 min | 2–3 h |
| 7 Authoring | ~10 min | 1–2 h |
| 8 Six levels | ~10 min plus fixes | 2–3 days |
| 9 UI | ~15 min | 4–6 h |
| 10 Polish | 15–20 min | ~1 day |
| 11 Validation | depends on findings | 1–1.5 days |
| **Total** | **roughly 2.5–3 h plus fixes** | **roughly 8–11 working days** |

The hands-on work sets the schedule, mainly toy art and level tuning. The spec's 8–10 days assumes two developers. If time runs short, cut in this order: haptics, scenery, extra block faces, particles. Never cut the Phase 3 gate.

---

## 13. Definition of done

- Every acceptance criterion in section 9 of `laser-slice-prototype.md` passes on the target phone, with the two agreed changes: Level 1's supports and no audio.
- All six levels are completed within their move budget by a recorded route.
- All Edit Mode and Play Mode tests pass; the console is clean through a full playthrough.
- Performance targets in 10.4 are met, with device name and peak piece count recorded.
- `Assets/Low-Poly_Mega_Pack` and `Assets/Layer Lab` show no changes in git.
- `.claude/hooks/check-conventions.sh` reports nothing.
- Nothing outside the spec's scope was added.

---

## 14. Implementation checklist

**Setup and foundation**
- [ ] Plan saved in the repo; TMP Essentials imported; player, time and layer settings applied
- [ ] Board fits three ratios; pegs, ramps and physics materials work
- [ ] Mobile URP asset adjusted

**Slicing (gate)**
- [ ] `PolygonSlicer` tests pass
- [ ] Block baked, cut and re-cut on a phone
- [ ] Arch finding confirmed in Box2D
- [ ] **Go / no-go decided**

**Toys and full slicing**
- [ ] Duck and wagon pass the readability gate
- [ ] Multi-piece strokes, guards, pool and budget work
- [ ] No allocation per cut after warm-up

**Game**
- [ ] States, scoring, settle, pause and retry pass tests
- [ ] Authoring gizmos and level validation in place
- [ ] Six levels built, each with a verified route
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

**Next step after approval:** Phase 1.
