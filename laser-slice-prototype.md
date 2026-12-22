# Laser Slice

**Unity prototype design specification**  
**Working title** · Laser Slice  
**Format** · Portrait mobile physics puzzle  
**Team and estimate** · Two Unity developers, 8–10 working days for the first playable build  
**Scope** · One low-poly toy workshop, three cuttable object templates, and six short levels

## 1. Game concept

The player draws a laser line across a pile of alphabet blocks, rubber ducks, and toy wagons. Each toy the line splits becomes two independent pieces. Gravity pulls those pieces down through a field of fixed pegs and ramps. Cutting a wagon can also remove the support beneath a stack of intact blocks and send the entire pile tumbling.

Each level gives the player a limited number of cuts and a collection target. The main decision is **where to cut so that the resulting pieces can pass through the gaps below**. A cut near the middle may leave two chunks too wide to pass. A diagonal cut can create a wedge that turns as it falls and clears the opening.

The first playable build should test whether players can predict this difference, learn from a jam, and choose a better second cut.

## 2. What the player sees

The camera looks straight at a vertical workshop board that fills the portrait play area. **Low-Poly_Mega_Pack** sets the visual style. Keep the toys' faceted surfaces, bold color regions, and recognizable markings. Shallow depth, contact shadows, and visible cut edges give the pieces volume. All movement and collisions take place on one 2D plane.

| Screen area | What it shows |
| --- | --- |
| Top | Remaining cuts on the left, level number in the center, pause on the right |
| Upper board | A single toy in the opening levels, then stacks of toys with visible points of support |
| Middle board | Fixed pegs and staggered ramps. Open gaps show the routes pieces can take. |
| Bottom of board | A visible collection slot spanning the playable width |
| Bottom HUD | Collected percentage, with a target marker when the objective is below 100% |

### Workshop assets

Use the [Toys](Assets/Low-Poly_Mega_Pack/Prefabs/Toys-Low_Poly_Big_Pack/) and [Tools](Assets/Low-Poly_Mega_Pack/Prefabs/Tools-Low_Poly_Big_Pack/) prefabs as the source art. The first three rows define the complete set of cuttable templates.

| Role | Source prefabs | How to use them |
| --- | --- | --- |
| Block | `cube_ABCDFE`, `cube_567890` | Face a letter or number toward the camera. Use the same square outline for the large tutorial block and smaller stackable blocks. |
| Duck | `duckRubber` | Show the duck in profile so the bill and eye are easy to read. Keep the belly broad enough to bridge two pegs. |
| Wagon | `trainTrailer_1` | Show the wagon from the side. Give it a wide, flat top for stacking blocks. Keep wheel details within the body outline so they cannot snag on pegs. |
| Fixed hardware | `bolt`, `hex_nut` | Mount on peg faces and ramp ends. Build the ramps, pegs, board, and collection slot from simple faceted shapes sized to the intended gaps. |
| Workshop scenery | `wooden_toolbox`, `hammer`, `paint_brush`, `cable_reel` | Place a few tools along the outer frame, clear of the playfield. Scenery has no collisions and contributes no area. |

## 3. Controls and the play loop

1. **Read the pile.** The player looks for a wide object holding up the stack, a part caught on a peg, or a narrow path near the bottom.
2. **Aim.** Touch and drag across the board. A straight preview connects the start point to the current touch position. The player can start on empty space and draw through the object.
3. **Cut.** Lift the finger. The laser flashes along the previewed segment and splits every eligible body the segment crosses fully. A single gesture costs one move when at least one body splits, even when it cuts several bodies.
4. **Watch the pile respond.** Fragments rotate and collide. Smaller intact pieces can drop as their support disappears. A fragment that jams can be cut again.
5. **Collect or adjust.** The collection bar rises as material passes through the bottom slot. If the target remains unmet, the player lines up another cut around whatever is still caught.

A tap, a drag below the minimum screen distance, or a cut that splits nothing consumes no move. In that case, show brief feedback at the line with minimal visual interruption. Touches that start on HUD controls, interrupted gestures, and a second finger do not trigger cuts.

### Valid cuts

- Use the finite drawn segment, beginning and ending where the player touched and released. Both ends must be outside the body, and the segment must pass right through it, leaving at least two viable fragments. A dented body can be passed through in more than one place, such as a head and a tail: every such place is cut, so one stroke can make three or more fragments from one toy.
- A partial stroke that stops inside an object leaves it intact. A tangent that skims the edge also leaves it intact.
- Static obstacles stay in place. The beam can visually pass over them and still affect eligible objects farther along the same segment. Give obstacles a distinct material and mounting detail to make their role readable.
- Previously cut pieces follow the same rules as intact objects. The player can aim again as soon as the previous cut is applied. Moving fragments are valid targets.
- Use a short visual response to a valid cut. The board stays visible while fragments fall because their movement is the main feedback.

## 4. Progress, moves, and level states

Use **collected area as a percentage of the level's starting cuttable area**. An intact block counts if it reaches the slot. Splitting a body creates two smaller contributions that sum to the original. Static geometry and cosmetic particles contribute zero.

```text
progress = collected cuttable area / starting cuttable area
```

Update progress when a piece crosses the bottom collection line. Consume the piece once and play a short collection effect. Use the full-precision value for the objective check. Display the percentage rounded down until the target is actually reached. For a 100% objective, a small tolerance can absorb floating-point error after all material has been accounted for.

| State | Rule |
| --- | --- |
| Ready | Load the authored arrangement and give it a short physics settle before enabling input. |
| Playing | Accept cuts while the player has moves left. Award collection progress as objects fall. |
| Last cut settling | At zero moves, disable further cuts and keep physics active while the result plays out. Show a quiet status such as “Collecting…” if the delay is noticeable. |
| Success | Complete immediately when the actual collection fraction reaches the target. Give a brief completion animation and a Next button. |
| Retry | After the final pile settles below the target, show the achieved percentage and Retry. Restore the authored layout, starting move count, and zero progress. |
| Paused | Suspend physics and clear any in-progress gesture. Resume with the same arrangement and progress. |

For last-cut settlement, account for sleeping or near-rest pieces and give new collections time to finish. An object still falling towards the collector keeps the level pending. Design the board so completed routes clear within a few seconds. Treat a stuck simulation as an issue to diagnose during playtesting.

## 5. First six levels

Each layout should have a documented intended route and room for alternative valid solutions. Starting move counts and targets below are tuning values. Verify them against the actual layouts before sending a test build.

| Level | Setup | What it teaches | Cuts | Target |
| --- | --- | --- | ---: | ---: |
| 1 · First Cut | A large alphabet block bridges a single opening. A guide shows a vertical stroke through its center. | Split the block and watch both halves tip into the gap. | 3 | 100% |
| 2 · The Wedge | A rubber duck rests across two fixed pegs. | Compare a centered cut with a shallow diagonal through the belly that creates a wedge narrow enough to turn through the gap. | 4 | 95% |
| 3 · Clear the Support | A wagon carries small number blocks above a side opening. | Cut the loaded end of the wagon to release several intact blocks. | 4 | 90% |
| 4 · Workshop Drop | Small letter and number blocks rest on the duck's back above staggered ramps and a center peg. | Predict which pieces will clear the peg after sliding off the first ramp. | 6 | 90% |
| 5 · Jam | A duck and a large alphabet block can wedge against the same ramp. | Re-cut the trapped piece to free the other toy. | 5 | 90% |
| 6 · One Line | A duck and a loaded wagon sit on separate supports. One diagonal crosses both bodies. | Split both toys with one stroke and choose which side of the pile opens first. | 5 | 95% |

Vary block size, exposed markings, obstacle spacing, starting orientation, and supported load. Check that each stack stays in place during the initial settle and that the player can see the intended opening before aiming.

## 6. Unity implementation

### Scene and authoring

Use one portrait gameplay scene with an orthographic camera. Define the board and its collision boundaries in world units. Fit the whole playable width on supported phone aspect ratios and keep HUD controls inside the safe area. Level data should capture starting object templates, transforms, obstacles, move budget, collection target, and optional first-cut guide. A developer should be able to author a new layout by editing level data and placing obstacles.

Use a dynamic `Rigidbody2D` and a `PolygonCollider2D` for each toy and fragment. Use static 2D colliders for pegs, ramps, and side boundaries. The collection line sits below the final obstacles. Keep the entire bottom route visible above the HUD. Arrange the initial positions with enough clearance to avoid unstable overlap when the level starts.

### Preparing the pack for cutting

Keep the imported assets unchanged. Create separate gameplay prefabs outside `Assets/Low-Poly_Mega_Pack`. The source toys include a 3D `Rigidbody` and `MeshCollider`. Leave those components out of the gameplay prefabs, including their children. Use only the visual parts of the tool prefabs for hardware and scenery.

1. Choose the view in the asset table and capture each toy's appearance in the Editor using the pack's [URP material](Assets/Low-Poly_Mega_Pack/Materials/Atlas_Warcool_v2.mat). Keep the lighting consistent across the set.
2. Author a **2D outline** for each template. It follows the toy's silhouette, including real dents such as the duck's nape and the gap under its bill, and its edges never cross. Simplify the wagon to a flat-topped box so its wheels cannot snag. Check that a block resting on the duck appears to touch it. An empty area should never look cuttable or support a floating toy.
3. Show the toy's own 3D model, squashed to the piece depth and trimmed to the outline. Store the model in the original toy's local coordinates. Use the same outline for collisions, cut tests, and area accounting.
4. On each split, trim the model to each new outline, so a cut through a letter leaves the correct portion on each half. Cut faces stay open, because the camera looks along them. Give new cut edges a narrow, contrasting strip visible from the front. Keep earlier cut edges visible when a piece is cut again.

### Cutting one or more bodies

Validate the split on a single alphabet block before testing the duck and wagon. Apply the same rules to all three templates and their fragments.

1. Convert the touch segment into board coordinates. On the next simulation update, take a snapshot of the intersected bodies and resolve the stroke against their current transforms.
2. For each candidate, find every place where the finite segment passes right through the outline, and split the outline along all of them. Skip a place that would leave a fragment below the minimum area or thickness, and still cut the others.
3. If at least one body has a valid split, spend one move. Replace each eligible parent with all of its fragments together, before the next physics step. A fragment created by the current cut becomes eligible on the next gesture.
4. Use each outline for the fragment collider and the visible cut geometry. Preserve the parent material and position. Give each piece mass in proportion to its area and preserve the parent motion at the fragment centroid so a moving piece continues along the same path. Gravity and contacts produce the main separation.
5. Preserve the parent's total contribution to the collection target. Assign the first child's contribution from its share of the parent shape and give the second child the remainder. Keep cosmetic crumbs separate from physical and scoring fragments.

A light edge flash, a contrasting cut face, and a few pooled particles are enough for the first art pass. The physics effect should remain readable without particles. Tune collider friction and bounciness so that ramps redirect pieces and jams are understandable. Use an authored minimum fragment size and an active fragment budget to limit physics load. A stroke rejected by either guard follows the same no-cost rule when nothing splits.

### Collection and accounting

Every live body carries its remaining contribution. When its representative point crosses the collection line downward within the board, retire the body and add its contribution once. A trigger can provide immediate feedback, with a fixed-step crossing check available for fast bodies that skip over a thin trigger. Keep the collector clear of physical blockers underneath the visible opening. Use side boundaries to keep fragments from leaving the board through unscored exits.

On retry, restore from the original level definition and clear all runtime pieces, pending cuts, progress, and effects. If a cut and collection overlap in one update, resolve a fixed order and ignore retired bodies so the same material cannot score twice.

### Device checks

- Use one simulation path for editor mouse input and phone touch input where practical.
- Start with simple outlines (about 20 corners at most) and a bounded number of fragments. Profile the busiest layout on a representative Android phone before adding denser piles or elaborate effects.
- Aim for 60 fps on the selected target device during a representative cascade. Capture the test device and peak fragment count when reporting results.
- Check the top HUD, cut preview, narrowest opening, and bottom collector on both a tall phone and a shorter portrait aspect ratio.

## 7. Feedback and presentation

| Event | Feedback |
| --- | --- |
| Aiming | Thin bright beam with a dark outline and a distinct endpoint. The preview stays legible over both light and dark objects. |
| Confirmed cut | Brief laser flash, one short sound, optional light haptic, and a clearly visible new cut face |
| Collision | Short material-dependent contact sound and modest bounce. Group rapid contacts so cascades stay readable and comfortable. |
| Landing in the collector | Small burst at the bottom, progress tick, and a stronger response when many pieces arrive together |
| Failed gesture | Brief dim line and subtle feedback. The move count stays unchanged if nothing splits. |
| Goal reached | The board remains visible long enough to see the result, followed by a small completion panel |

Take the toy colors from the pack's shared atlas. Use a muted board and darker hardware so the movable toys stand out. Pick the beam and collector accents after checking them against all three toys at phone size. The beam follows the drawn segment exactly. Highlight the full collection slot when a piece crosses it.

## 8. Scope and delivery plan

The first build includes aim, slice, physics, collection, six levels, pause, retry, and basic completion feedback. It uses a single board theme and progression through the six layouts. Defer boosters, ads, purchases, story, cosmetics, online features, and arbitrary 3D mesh cutting until the core is validated. Pieces show trimmed 3D models, but every cut is flat.

| Working days | Developer A | Developer B | Shared checkpoint |
| --- | --- | --- | --- |
| 1–2 | Touch input, cut preview, split on a test block | Prepare the alphabet block, board, camera, fixed obstacles, and collector | Cut through a letter on a phone and follow both halves into the collector. |
| 3–5 | Repeat cuts, starting mass, move rules, scoring, retry | Prepare the duck and wagon, first layouts, split and collection feedback | Play the block, duck, and support-release levels from start to finish. |
| 6–8 | Edge cases, final-cut settlement, frame profiling | Finish six layouts, tutorial and HUD, feedback polish | Test the complete sequence on a target phone. |
| 9–10 if needed | Fix cut or accounting issues | Tune geometry, readability, and device layout | Run an observed playtest and record findings. |

## 9. Acceptance criteria

- A clean stroke through one object makes two separate visible pieces. Both move and collide naturally.
- All three toys remain recognizable at phone size. A second cut preserves the placement of markings and earlier cut edges. No duplicate toy remains behind the fragments.
- Blocks visibly touch their supports. A stroke through empty space beside the duck's neck or wagon wheels costs zero moves.
- One valid stroke through two eligible objects splits both and costs exactly one move. A partial, tangent, empty, or HUD-originating gesture costs zero.
- Removing a supporting piece causes nearby intact objects to fall through physics. The player can re-cut a fragment lodged on a peg.
- Collection increases only when material reaches the bottom. Repeated slicing, particles, and duplicate detection never add extra progress.
- The last move can still win while pieces are falling. An unresolved jam below target leads to Retry after the pile settles.
- All six levels can be completed within their starting budgets using verified routes. Restarting any level restores its initial state.
- The full playfield and controls are readable in portrait on the test devices. The densest cascade stays responsive within the prototype's device budget.

### First playtest

Use a small observed group. Ask players to play Levels 1–3 with no coaching after the first visual guide. Record the first stroke, the first jam, and what they change on their next attempt. Capture counts for accepted cuts, invalid gestures, retries, time to first valid cut, and whether they finish the support-release level.

The most important qualitative signal is a player who sees a jam and **deliberately changes the angle or position of the next cut**. If players repeatedly swipe without looking at where fragments land, first adjust the gap geometry, camera readability, and feedback. If they understand the geometry and still enjoy replaying the same setup, the prototype is ready for more level design.
