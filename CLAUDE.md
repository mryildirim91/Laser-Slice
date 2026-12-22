# Laser Slice

Portrait mobile physics puzzle prototype: draw a laser line to cut objects so the pieces fall into the collector.

- Root namespace: `LaserSlice`

## Coding conventions

Always follow these:

@unity_coding_conventions.md

## Game design

`laser-slice-prototype.md` is the design spec: cut rules, scoring, level states, the six levels, scope, and acceptance criteria. Read the relevant sections before working on gameplay, levels, UI, or feedback.

## Slicing and physics

Toys are the asset pack's own 3D models, cut at run time, with 3D physics locked to the board plane (decided after Phase 4). Do not build on the 2D outline code (`PolygonSlicer`, `FragmentMeshBuilder`, `ToyArtworkBaker`): it stays only until Phase 4b of `implementation-plan.md` replaces it.
