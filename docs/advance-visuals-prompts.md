# Advanced visuals: prompts and decisions

| | |
|---|---|
| **Date** | 2027-01-02 |
| **Goal** | A more realistic planet surface, glowing light sources and soft shadows |
| **Made with** | Claude Code (Claude Opus 5.6), Unity 6000.3.31f1, Blender 4.5.18 LTS |

## Prompt 1

> Please update this C# Unity game to make the surface terrain look more realistic.
> Please use Blender, PBR materials, Instancing, Normal maps, Soft Shadows, Bloom, Reflections, Volumetric light.
> The focus of this change should just be for the surface of the plant so the ground and cliffs have more realistic look however the light sources like the batteries charging should also update their effect on the environment by using bloom.  Additionally, all structures that create shadows should use soft shadows.
> Please capture the prompts and follow up questions and answers in a new document under docs named advance-visuals-prompts.md

"Surface of the plant" was read as "surface of the planet".

## Follow-up questions and answers

None. Claude asked no questions before building this. It made the choices below itself, so they are the ones to challenge.

| Choice | Why |
|---|---|
| Keep Unity's built-in render pipeline, with our own bloom and volumetric light | Moving to URP would mean rewriting every shader and adding packages. |
| Switch the project from gamma to linear colour space | Physically based materials and bloom are only correct in linear light. |
| Leave the rules and the height grid alone | The new ground matches the simulation wherever anyone can stand, so movement and LAN games work as before. |
| Leave plants, ship, rover and generator models as they are | The request was for the surface only. |
| Add patches of ice on low ground | Dust hardly reflects anything. Ice gives reflections a place to show. It does not affect movement. |
| Move the sun to the upper left of the default view | It used to shine from behind the camera, which made small stones look like dents. |

## What was built

| Requested | How | Where |
|---|---|---|
| Blender | A script models 4 boulders, 2 pebbles and 4 cliff blocks, and makes the textures. Stones in the dust and gravel textures are modelled and rendered from above. | `Tools/Blender/surface_assets.py` |
| PBR materials | Colour, height, ambient occlusion and roughness for dust, gravel and rock, lit by Unity's standard PBR model | `PlanetXGround.shader`, `PlanetXRock.shader` |
| Normal maps | One per layer, projected from three sides on steep rock | `PlanetXSurface.cginc` |
| Instancing | Boulders and cliffs are batched by the graphics card; pebbles are drawn with `RenderMeshInstanced` | `SurfaceScatter.cs` |
| Soft shadows | The sun's shadows are sharp at the base and blur with distance. Headlights, engine and batteries use Unity's soft shadows. | `PlanetXSoftShadows.shader`, `SurfaceLighting.cs` |
| Bloom | Everything brighter than white glows: charge bars, lamps, windows, engine flame | `SurfaceFx.cs`, `PlanetXPost.shader` |
| Reflections | A probe follows the camera. Ice reflects most, rock a little. | `SurfaceLighting.cs`, `PlanetXSky.shader` |
| Volumetric light | Dust in the air catches the sun and the lamps. It is thicker in basins and darker behind cliffs. | `PlanetXPost.shader` |

**Charging batteries** now light the ground and cliffs around them. The light pulses while they charge, gets brighter as they
fill, is orange up to the first bar and green after that. A full battery that is still connected throbs slowly, as before.

## Measured

Time per frame at 1600 x 900, over 9 staged views before and 12 after. 16.7 ms is 60 frames per second.

| Graphics card | Before | After |
|---|---|---|
| NVIDIA RTX 3050 Laptop | about 2 ms | 4.5 to 7.5 ms |
| Intel Iris Xe | not measured | 8.8 to 18.8 ms |

## Known limits

- Cliffs cast shadows through the dusty air, but ships and rocks do not. They do cast normal shadows on the ground.
- Reflections show the sky and the surroundings roughly. They are not exact mirror images.
- The mini map keeps its simple colours and does not show ice.

## Change the look

- **Glow, haze:** `BloomStrength`, `BloomThreshold` and `DustDensity` in `SurfaceFx.cs`
- **Ground and rock:** the materials in `Assets/Resources/Surface`. Colours come from `Palette.cs`.
- **Rocks and textures:** edit the Blender script, then run it from the project folder. Unity imports the result with the right
  settings (`SurfaceImporter.cs`).

  ```powershell
  blender --background --factory-startup --python Tools/Blender/surface_assets.py -- Assets/Resources/Surface
  ```

  With Blender from the Microsoft Store, use `blender-launcher.exe` instead of `blender`.
