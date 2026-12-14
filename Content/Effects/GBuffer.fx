// G-buffer pass of the 2.5D renderer.
// Writes three targets per pixel:
//   COLOR0  albedo.rgb, metal
//   COLOR1  normal * 0.5 + 0.5, roughness (0 = nothing drawn here)
//   COLOR2  glow.rgb, depth (world z packed into 0..1)
// Two techniques: Mesh for the 3D level geometry, Sprite for everything
// drawn through SpriteBatch (R-01, machines, doors...).

#if OPENGL
#define SV_POSITION POSITION
#define VS_SHADERMODEL vs_3_0
#define PS_SHADERMODEL ps_3_0
#else
#define VS_SHADERMODEL vs_4_0_level_9_3
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 ViewProjection;
float2 DepthRange;      // x = nearest z, y = farthest z (for packing)
float3 GlowColor;
float GlowStrength;
float SpriteBump;       // how strongly sprite shading is turned into bumps
float SpriteGlow;       // sprites: how much bright saturated pixels glow
float SpriteRough;
float SpriteMetal;

texture AlbedoMap;
texture NormalMap;
texture DetailMap;
texture SpriteTexture;

sampler2D AlbedoSampler = sampler_state { Texture = <AlbedoMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
sampler2D NormalSampler = sampler_state { Texture = <NormalMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
sampler2D DetailSampler = sampler_state { Texture = <DetailMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Wrap; AddressV = Wrap; };
sampler2D SpriteSampler = sampler_state { Texture = <SpriteTexture>; };

// SpriteNormal technique: a normal map with the same layout as the sprite sheet
// (x right, y down, z towards the viewer, packed into 0..1)
texture SpriteNormalTexture;
sampler2D SpriteNormalSampler = sampler_state { Texture = <SpriteNormalTexture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Clamp; AddressV = Clamp; };
float SpriteFlip;       // -1 when the sprite is drawn mirrored

struct GBufferOut
{
    float4 Albedo : COLOR0;
    float4 Normal : COLOR1;
    float4 Glow   : COLOR2;
};

float PackDepth(float z)
{
    return saturate((z - DepthRange.x) / (DepthRange.y - DepthRange.x));
}

// ---------------------------------------------------------------- mesh

struct MeshIn
{
    float3 Position : POSITION0;
    float3 Normal   : NORMAL0;
    float3 Tangent  : TANGENT0;
    float2 TexCoord : TEXCOORD0;
    float  Shade    : TEXCOORD1;
};

struct MeshOut
{
    float4 Position : SV_POSITION;
    float2 TexCoord : TEXCOORD0;
    float3 Normal   : TEXCOORD1;
    float3 Tangent  : TEXCOORD2;
    float  Depth    : TEXCOORD3;
    float  Shade    : TEXCOORD4;
};

MeshOut MeshVS(MeshIn input)
{
    MeshOut output;
    output.Position = mul(float4(input.Position, 1), ViewProjection);
    output.TexCoord = input.TexCoord;
    output.Normal = input.Normal;
    output.Tangent = input.Tangent;
    output.Depth = input.Position.z;
    output.Shade = input.Shade;
    return output;
}

GBufferOut MeshPS(MeshOut input)
{
    float4 albedo = tex2D(AlbedoSampler, input.TexCoord);
    float4 nmap = tex2D(NormalSampler, input.TexCoord);
    float4 detail = tex2D(DetailSampler, input.TexCoord);

    float3 n = normalize(input.Normal);
    float3 t = normalize(input.Tangent - n * dot(input.Tangent, n));
    float3 b = cross(n, t);
    float3 tn = nmap.xyz * 2 - 1;
    float3 normal = normalize(t * tn.x + b * tn.y + n * tn.z);

    // cavity (from the texture) and the baked corner darkening (from the mesh)
    float shade = nmap.a * input.Shade;

    GBufferOut o;
    o.Albedo = float4(albedo.rgb * shade, detail.g);
    o.Normal = float4(normal * 0.5 + 0.5, max(detail.r, 0.04));
    o.Glow = float4(GlowColor * detail.b * GlowStrength, PackDepth(input.Depth));
    return o;
}

// ---------------------------------------------------------------- sprites

struct SpriteIn
{
    float4 Position : SV_POSITION;
    float4 Color    : COLOR0;
    float2 TexCoord : TEXCOORD0;
};

float Height(float2 uv)
{
    float4 c = tex2D(SpriteSampler, uv);
    // brightness as height, and the silhouette rounds off towards its edge
    return dot(c.rgb, float3(0.3, 0.5, 0.2)) * 0.6 + c.a * 0.6;
}

GBufferOut SpriteShade(SpriteIn input, float4 normalMap)
{
    float4 tex = tex2D(SpriteSampler, input.TexCoord);
    float alpha = tex.a * input.Color.a;
    clip(alpha - 0.5);

    float3 albedo = tex.rgb * input.Color.rgb;

    // emboss: neighbouring screen pixels give the slope of the "surface"
    float2 dx = ddx(input.TexCoord);
    float2 dy = ddy(input.TexCoord);
    float gx = Height(input.TexCoord + dx) - Height(input.TexCoord - dx);
    float gy = Height(input.TexCoord + dy) - Height(input.TexCoord - dy);
    float3 normal = normalize(float3(-gx * SpriteBump, -gy * SpriteBump, 1));

    // a real normal map wins wherever it has coverage (effects drawn on the sheet don't)
    float3 mapped = normalMap.rgb * 2 - 1;
    mapped.x *= SpriteFlip;
    normal = lerp(normal, normalize(mapped + float3(0, 0, 0.001)), step(0.5, normalMap.a));

    // lights, screens and eyes in the art are bright and saturated: let them glow
    float hi = max(albedo.r, max(albedo.g, albedo.b));
    float lo = min(albedo.r, min(albedo.g, albedo.b));
    float glow = smoothstep(0.55, 0.9, hi) * smoothstep(0.3, 0.65, hi - lo) * SpriteGlow;

    // ...but not orange/yellow paint (R-01's panel and hands, hazard stripes)
    float greenShare = albedo.g / max(hi, 0.01);
    float paint = step(hi - 0.001, albedo.r) * smoothstep(0.12, 0.22, greenShare) * (1 - smoothstep(0.75, 0.92, greenShare)) * step(albedo.b, albedo.g);
    glow *= 1 - paint * 0.9;

    GBufferOut o;
    o.Albedo = float4(albedo, SpriteMetal);
    o.Normal = float4(normal * 0.5 + 0.5, SpriteRough);
    o.Glow = float4(albedo * glow, PackDepth(0));
    return o;
}

GBufferOut SpritePS(SpriteIn input)
{
    return SpriteShade(input, float4(0.5, 0.5, 1, 0));
}

GBufferOut SpriteNormalPS(SpriteIn input)
{
    return SpriteShade(input, tex2D(SpriteNormalSampler, input.TexCoord));
}

technique Mesh
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MeshVS();
        PixelShader = compile PS_SHADERMODEL MeshPS();
    }
};

technique Sprite
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL SpritePS();
    }
};

technique SpriteNormal
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL SpriteNormalPS();
    }
};
