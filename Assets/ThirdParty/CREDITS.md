# Third-party assets used in Hoop Rush

The only third-party assets are two CC0 (public domain) textures: free to use, no attribution required.
They are credited here anyway for transparency in the coursework report.

| File | Asset | Author | Source | Licence |
|---|---|---|---|---|
| PolyHaven/laminate_floor_02_diff_1k.jpg, laminate_floor_02_nor_gl_1k.jpg | Laminate Floor 02 (1K, colour + normal map) | Charlotte Baglioni (photography), Dario Barresi (processing) | https://polyhaven.com/a/laminate_floor_02 | CC0 |

Everything else is made by the project itself:
- Court markings, ball, net, crowd, arena, meshes and materials: generated in code by Assets/Editor/HoopRushSceneBuilder.cs.
- Sounds (bounce, swish, buzzer, crowd murmur and cheer, whoosh, dunk slam): synthesised with Python scripts
  (~/HoopRush/tools/make_arena_sounds.py for the arena sounds).
- XR rig, hand visuals and device simulator: Unity XR Interaction Toolkit and XR Hands package samples.
