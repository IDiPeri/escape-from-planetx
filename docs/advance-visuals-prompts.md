# Advanced visuals: prompts and decisions

| | |
|---|---|
| **Date** | 2027-01-02 |
| **Goal** | A more realistic planet surface, machines, plants and pilot, glowing light sources and soft shadows |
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
| Leave plants, ship, rover and generator models as they are | The request was for the surface only. Prompt 2 changed the machines. |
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

## Prompt 2

> please continue making the materials and lighting look more realistic for the rover, the generator, the battery and the space ship

Claude asked no follow-up questions. It made these choices itself:

| Choice | Why |
|---|---|
| Model the four machines again in Blender | Real edges are slightly round and catch the light. The old shapes had razor-sharp edges, so better materials alone would not have helped. |
| Keep sizes and attachment points | Cargo, charge bars, headlights and movement work as before. |
| Keep the owner's colour on the trim | Players in a LAN game still recognise their own machines. |
| Put dust low on the machines and soot around the ship's engine | It ties them to the planet and the crash. |

| Part | How | Where |
|---|---|---|
| Shapes | Panels, tyres with tread, glass panes, landing legs, ladder, steering jets, pipes, battery terminals | `Tools/Blender/machine_assets.py` |
| Materials | Painted panels with seams and rivets, brushed metal, copper, rubber, glass and lamps. Paint is worn to bare metal along edges. | `PlanetXMachine.shader`, `MachineArt.cs` |
| Lighting | A lamp above the ship's door lights the ground with soft shadows and haze. Tail lights, beacon and headlights glow. | `WorldView.cs` |
| Reflections | The probe is twice as sharp, for metal and glass | `SurfaceLighting.cs` |

## Prompt 3

> now make the pilot and the plants look more realistic including adding some moving legs and arms for the pilot when walking and using the pick axe

Claude asked no follow-up questions. It made these choices itself:

| Choice | Why |
|---|---|
| Pose the pilot in code instead of playing recorded animations | Feet can follow the distance really walked, so they do not slide, and the pickaxe can follow the mining work. |
| Draw the pilot closer to the ore than the simulation has them | Mining works from over 2 m away, and the pickaxe would hit the air. The rules are unchanged. |
| Put carried items on the ground while mining | Both hands are on the pickaxe. |
| Use the hands for all other work | A pickaxe makes no sense for repairs or batteries. |
| Keep the plants maroon | It is the look of this planet. |

| Part | How | Where |
|---|---|---|
| Pilot | 13 jointed parts and a pickaxe: suit with folds, gold visor, life support, helmet lamps. The trim shows the owner's colour. | `Tools/Blender/machine_assets.py`, `MachineArt.cs` |
| Movement | Hands and feet are placed first, then elbows and knees bend to fit. Walking, mining (two swings per ore, with sparks), other work, carrying, standing. | `PilotRig.cs` |
| Plants | 3 trees and 3 shrubs with bark and single leaves, drawn with instancing | `Tools/Blender/plant_assets.py`, `SurfaceScatter.cs` |
| Leaves | Veins, light shining through, slight colour differences, a little wind | `PlanetXPlant.shader` |

## Measured

Time per frame at 1600 x 900, in staged views. The views differ between the prompts, so the
columns are not an exact comparison. 16.7 ms is 60 frames per second.

| Graphics card | Before | After prompt 1 | After prompt 2 | After prompt 3 |
|---|---|---|---|---|
| NVIDIA RTX 3050 Laptop | about 2 ms | 4.5 to 7.5 ms | 4.8 to 8.8 ms | 4.8 to 5.9 ms |
| Intel Iris Xe | not measured | 8.8 to 18.8 ms | 10.7 to 24.9 ms | 10.3 to 15.7 ms |

Prompt 3 was measured with the pilot and among plants, not at a busy generator, which is the slowest view.

Hiding the new machines in the slowest view on Intel saved 1.4 ms of 24.9 ms.

## Known limits

- On Intel graphics the busiest scenes run at about 40 frames per second. Most of that time goes into the ground where several
  lamps light it at once.
- The pilot jogs at the one speed the game has; there is no slow walk.
- Plants sway in the wind but do not react to anyone walking or driving through them.
- Cliffs cast shadows through the dusty air, but ships and rocks do not. They do cast normal shadows on the ground.
- Reflections show the sky and the surroundings roughly. They are not exact mirror images.
- The mini map keeps its simple colours and does not show ice.

## Change the look

- **Glow, haze:** `BloomStrength`, `BloomThreshold` and `DustDensity` in `SurfaceFx.cs`
- **Ground and rock:** the materials in `Assets/Resources/Surface`. Colours come from `Palette.cs`.
- **Pilot:** stride, swing and poses in `PilotRig.cs`
- **Plants:** leaf and bark colours in `Palette.cs`; wind and light through leaves in `Plant.mat`
- **Machines:** colours, metal and shine in the table in `MachineArt.cs`; wear in `Machine.mat`
- **Rocks and textures:** edit the Blender script, then run it from the project folder. Unity imports the result with the right
  settings (`SurfaceImporter.cs`).

  ```powershell
  blender --background --factory-startup --python Tools/Blender/surface_assets.py -- Assets/Resources/Surface
  ```

  For the machines and the pilot, run `Tools/Blender/machine_assets.py` the same way; for the plants, `plant_assets.py`.

  With Blender from the Microsoft Store, use `blender-launcher.exe` instead of `blender`.
