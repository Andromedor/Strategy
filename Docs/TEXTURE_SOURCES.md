# Texture source notes (2027-01-01)

All five source packs are official ambientCG 2K-JPG materials under [CC0 1.0 Universal](https://docs.ambientcg.com/license/), no paid downloads. Source ZIPs are staged outside Assets and not included in builds or the repository. The selected and processed PBR channels are embedded in twelve PNGs under `Assets/Art/Battlefield/HQTextures`.

| ID | Official source | Used in |
|---|---|---|
| Ground037 | https://ambientcg.com/a/Ground037 | grass/moss detail, roughness, normal and AO |
| Ground012 | https://ambientcg.com/a/Ground012 | soil/mud detail, displacement, roughness, normal and AO |
| Concrete032 | https://ambientcg.com/a/Concrete032 | concrete and mineral detail on terrain and building palette |
| Asphalt032 | https://ambientcg.com/a/Asphalt032 | road asphalt and patch palette detail, normal, roughness |
| Metal037 | https://ambientcg.com/a/Metal037 | metal coating/normal/metalness/roughness and painted-metal atlas detail |

Official archives follow `https://ambientcg.com/get?file=<ID>_2K-JPG.zip`. The maps are derived rather than untouched copies: ground detail is tonal/photo channel packing; normal RG and AO/smoothness are repacked with world XZ stochastic shader support; metal retains faction tint; prop atlas surfaces are blended into isolated original swatches, keeping UV coordinates, material GUIDs, original palette hues, glass, signs, roofs and emissive marks. No mesh, physics, road topology or dynamic crater BaseMap changes. Desktop 2048px max, Android 1024px ASTC 6x6 with mipmaps. Normal atlas imported as normal map; packed channels are linear. Source archives and unused maps are excluded from Unity.

Apply with `Tools/ApplyHQTextures` (`HQTextureSetup.Apply` for batch). Generators continue to use HQ maps when present, or their original procedural textures as fallback. Original atlases remain intact for fallback.
