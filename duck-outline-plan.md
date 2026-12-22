# Plan: a real-shaped outline for the duck

> **Done, and partly out of date.** After this plan, pieces went back to showing the trimmed 3D model and the flat picture was removed. `implementation-plan.md` describes the current method.

## Goal

The duck's outline follows its real shape, dents included. This removes the yellow wedges, stops blocks
resting on empty air, and stops a cut leaving two loose bits joined by nothing.

## The change

Each piece keeps **one outline**, which may now have dents. No convex parts.

Checked in Unity: `PolygonCollider2D` takes a dented outline as one dynamic body, its mass matches its area,
and the dent is empty. So the physics code does not change.

## Cut rule

- Both ends of the stroke must be outside the piece. This is the same as today for blocks.
- The line can pass through the piece in more than one place, for example the head and then the tail.
  Every place the stroke passes through is cut. A place the stroke does not reach is left alone.
- One stroke can therefore make **three or more pieces** from one toy. It still costs one move.
- If cutting one place would leave a crumb below the size limit, that place is left uncut and the others
  are still cut.

## Steps

0. **Save the current state.** Commit it, then remove the 3D trial. Its trimming assumes a convex outline.
1. **Slicer** (`PolygonSlicer.cs`): cut a dented outline into any number of pieces. If the line runs through
   or very near a corner, shift it by 0.01 units. This avoids the awkward special cases.
2. **Cutting** (`PieceField.cs`): accept any number of pieces, each keeping the parent's motion. The
   thickness limit measures the rubber-band shape around a piece.
3. **Drawing** (`FragmentMeshBuilder.cs`): fill a dented face with triangles (ear clipping), and keep the
   cream edge inside the shape.
4. **Outline** (`ToyArtworkBaker.cs`): trace the silhouette from the picture, then reduce it to about 20
   corners (the raw trace has 159). Hand edits keep working through **Edit Collider** and
   **Copy Outline To Template**.
5. **Tests**: add dented cases to `PolygonSlicerTests.cs` and `FragmentTests.cs`: two places cut at once,
   a stroke ending inside a dent, a line through a corner, and area kept over many random cuts.
6. **Documents**: update the design spec and `implementation-plan.md` (see below).

Blocks stay as they are. The wagon keeps its current outline unless you want it traced too.

**Done when:** the duck shows no yellow fill, a stroke through the empty nape cuts nothing, the nape slice
makes separate pieces, a block can rest in the nape, and all tests pass.

## Risks

| Risk | What to do |
|---|---|
| Pieces hook into each other through dents and jam | Play it on the duck first; smooth the outline if jams feel unfair |
| Unity splits the outline into several shapes, and the seams may catch on pegs | Test on pegs in step 2; use fewer corners |
| A piece has a very thin neck | Raise the minimum width if it looks wrong |
| Levels are harder to tune with more pieces per stroke | Expect this in Phase 8 |

## What this changes in the spec

`laser-slice-prototype.md` currently asks for the opposite: a **convex** outline with the artwork filling it,
"simplifying deep recesses around the duck's neck and wagon wheels". It also says a body splits when the
stroke crosses its boundary **twice**. Both lines need to change.

## Order

Do this **before Phase 5** (multi-piece strokes, pool and budget), which builds on the slicer.
