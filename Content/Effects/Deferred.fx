// Lighting and post for the 2.5D renderer.
//   Light      one point light, drawn as a quad round its reach, added up
//   Composite  ambient + fill + lights + glow + fog -> HDR scene
//   Scatter    the air round a light glowing, blocked by the walls (light shafts)
//   Reflect    wet floors mirror what's above them
//   Bright / Blur / Final   bloom, heat haze and tonemapping down to the screen

#if OPENGL
#define SV_POSITION POSITION
#define VS_SHADERMODEL vs_3_0
#define PS_SHADERMODEL ps_3_0
#else
#define VS_SHADERMODEL vs_4_0_level_9_3
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

// camera: the gameplay plane (z = 0) is exactly the 2D camera view
float2 CameraCenter;
float2 HalfView;
float CameraDistance;
float2 DepthRange;
float FrontZ;

// light
float3 LightPosition;
float3 LightColor;
float LightRadius;
float ShadowStrength;
float SpriteShadow;     // how dark R-01 and the machines make the walls behind them

// shadow / AO mask: one texel per tile, r = solid, g = blurred
float2 MaskOrigin;
float2 MaskSize;

// composite
float3 Ambient;
float3 FillColor;
float3 FillDirection;
float3 FogColor;
float FogDensity;
float GlowBoost;
float AoStrength;
float ScatterStrength;
float Wetness;

// post
float2 TexelSize;
float2 BlurDirection;
float Threshold;
float Exposure;
float BloomStrength;
float Saturation;
float3 Lift;
float3 Gain;
float Vignette;
float HazeStrength;
float Time;

texture AlbedoBuffer;
texture NormalBuffer;
texture GlowBuffer;
texture LightBuffer;
texture SceneBuffer;
texture BloomBuffer;
texture Mask;
texture ScatterBuffer;
texture HazeMap;

sampler2D AlbedoSampler = sampler_state { Texture = <AlbedoBuffer>; MinFilter = Point; MagFilter = Point; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D NormalSampler = sampler_state { Texture = <NormalBuffer>; MinFilter = Point; MagFilter = Point; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D GlowSampler = sampler_state { Texture = <GlowBuffer>; MinFilter = Point; MagFilter = Point; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D LightSampler = sampler_state { Texture = <LightBuffer>; MinFilter = Point; MagFilter = Point; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D SceneSampler = sampler_state { Texture = <SceneBuffer>; MinFilter = Linear; MagFilter = Linear; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D BloomSampler = sampler_state { Texture = <BloomBuffer>; MinFilter = Linear; MagFilter = Linear; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D ScatterSampler = sampler_state { Texture = <ScatterBuffer>; MinFilter = Linear; MagFilter = Linear; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D HazeSampler = sampler_state { Texture = <HazeMap>; MinFilter = Linear; MagFilter = Linear; MipFilter = None; AddressU = Wrap; AddressV = Wrap; };
sampler2D MaskSampler = sampler_state { Texture = <Mask>; MinFilter = Linear; MagFilter = Linear; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };

struct QuadIn
{
    float4 Position : POSITION0;
    float2 TexCoord : TEXCOORD0;
};

struct QuadOut
{
    float4 Position : SV_POSITION;
    float2 TexCoord : TEXCOORD0;
};

QuadOut QuadVS(QuadIn input)
{
    QuadOut output;
    output.Position = input.Position;
    output.TexCoord = input.TexCoord;
    return output;
}

float UnpackDepth(float d)
{
    return lerp(DepthRange.x, DepthRange.y, d);
}

// screen position + depth -> world position
float3 WorldPosition(float2 uv, float z)
{
    float2 xy = CameraCenter + (uv * 2 - 1) * HalfView * ((CameraDistance - z) / CameraDistance);
    return float3(xy, z);
}

float MaskAt(float2 world)
{
    return tex2Dlod(MaskSampler, float4((world - MaskOrigin) / MaskSize, 0, 0)).r;
}

// walks from the pixel towards the light through the tile mask. Only the part of
// the ray that is still between the block faces and the back wall can be blocked.
float Shadow(float3 p, float3 n)
{
    if (LightPosition.z <= p.z + 1)
        return 1;

    float reach = saturate((FrontZ - p.z) / (LightPosition.z - p.z));
    float2 start = p.xy + n.xy * 6;
    float2 end = start + (LightPosition.xy - start) * reach;

    float blocked = 0;

    [unroll]
    for (int i = 0; i < 10; i++)
    {
        float2 q = lerp(start, end, (i + 0.5) / 10.0);
        blocked = max(blocked, MaskAt(q));
    }

    return 1 - blocked * ShadowStrength;
}

// world position -> screen uv (inverse of WorldPosition)
float2 ScreenUV(float3 p)
{
    return (p.xy - CameraCenter) / (HalfView * ((CameraDistance - p.z) / CameraDistance)) * 0.5 + 0.5;
}

// 1 where a sprite was drawn into the G-buffer at this spot of the gameplay plane
float SpriteAt(float2 uv)
{
    float depth0 = (0 - DepthRange.x) / (DepthRange.y - DepthRange.x);
    float drawn = tex2Dlod(NormalSampler, float4(uv, 0, 0)).a;
    float depth = tex2Dlod(GlowSampler, float4(uv, 0, 0)).a;
    float inside = step(0, uv.x) * step(uv.x, 1) * step(0, uv.y) * step(uv.y, 1);
    return step(0.001, drawn) * step(abs(depth - depth0), 0.6 / 255.0) * inside;
}

// sprites live on the z = 0 plane: follow the ray to the light until it crosses that
// plane and look at what was drawn there. Fades with distance so the back wall only
// gets a soft hint and the floor right behind R-01 gets a proper shadow.
float SpriteOcclusion(float3 p)
{
    if (p.z > -2 || LightPosition.z <= 1)
        return 1;

    float t = -p.z / (LightPosition.z - p.z);
    float2 xy = lerp(p.xy, LightPosition.xy, t);
    float2 uv = (xy - CameraCenter) / HalfView * 0.5 + 0.5;
    float2 o = 1.5 / HalfView;

    float occ = SpriteAt(uv + float2(-o.x, -o.y)) + SpriteAt(uv + float2(o.x, -o.y))
              + SpriteAt(uv + float2(-o.x, o.y)) + SpriteAt(uv + float2(o.x, o.y));

    return 1 - occ * 0.25 * SpriteShadow * exp(p.z / 110);
}

float3 Shade(float2 uv, bool shadows)
{
    float4 normalRough = tex2D(NormalSampler, uv);
    clip(normalRough.a - 0.001);

    float4 albedoMetal = tex2D(AlbedoSampler, uv);
    float z = UnpackDepth(tex2D(GlowSampler, uv).a);
    float3 p = WorldPosition(uv, z);
    float3 n = normalize(normalRough.xyz * 2 - 1);

    float3 toLight = LightPosition - p;
    float dist = length(toLight);
    float3 l = toLight / max(dist, 0.001);

    float fade = saturate(1 - dist / LightRadius);
    fade *= fade;
    clip(fade - 0.0005);

    float ndl = saturate(dot(n, l));
    float3 v = normalize(float3(CameraCenter, CameraDistance) - p);
    float3 h = normalize(l + v);

    float rough = normalRough.a;
    float metal = albedoMetal.a;
    float power = exp2(11 * (1 - rough) + 1);
    float spec = pow(saturate(dot(n, h)), power) * (power + 8) / 50.0;

    float3 f0 = lerp(float3(0.04, 0.04, 0.04), albedoMetal.rgb, metal);
    float3 diffuse = albedoMetal.rgb * (1 - metal * 0.85);

    float shadow = shadows ? Shadow(p, n) * SpriteOcclusion(p) : 1;
    return (diffuse + f0 * spec) * ndl * LightColor * fade * shadow;
}

float4 LightPS(QuadOut input) : COLOR0
{
    return float4(Shade(input.TexCoord, true), 1);
}

float4 LightNoShadowPS(QuadOut input) : COLOR0
{
    return float4(Shade(input.TexCoord, false), 1);
}

// ---------------------------------------------------------------- light shafts

// cheaper version of Shadow for points floating in the air
float VolumeShadow(float3 p)
{
    float reach = saturate((FrontZ - p.z) / max(LightPosition.z - p.z, 1));
    float2 end = p.xy + (LightPosition.xy - p.xy) * reach;
    float blocked = 0;

    [unroll]
    for (int i = 0; i < 4; i++)
        blocked = max(blocked, MaskAt(lerp(p.xy, end, (i + 0.5) / 4.0)));

    return 1 - blocked;
}

// march the view ray from the surface out to the block faces and add up the light the air catches
float3 Scatter(float2 uv, int steps)
{
    float4 normalRough = tex2D(NormalSampler, uv);
    float zs = normalRough.a < 0.001 ? DepthRange.x + 40 : UnpackDepth(tex2D(GlowSampler, uv).a);
    float z1 = FrontZ;

    if (zs >= z1 - 1)
        return float3(0, 0, 0);

    float sum = 0;

    [unroll]
    for (int i = 0; i < steps; i++)
    {
        float3 p = WorldPosition(uv, lerp(zs, z1, (i + 0.5) / steps));
        float fade = saturate(1 - length(LightPosition - p) / LightRadius);
        sum += fade * fade * VolumeShadow(p);
    }

    return LightColor * sum * (z1 - zs) / steps * 0.0025;
}

float4 ScatterLowPS(QuadOut input) : COLOR0 { return float4(Scatter(input.TexCoord, 4), 1); }
float4 ScatterHighPS(QuadOut input) : COLOR0 { return float4(Scatter(input.TexCoord, 8), 1); }

float4 CompositePS(QuadOut input) : COLOR0
{
    float2 uv = input.TexCoord;
    float4 normalRough = tex2D(NormalSampler, uv);

    // nothing drawn here (outside the level): just the fog
    if (normalRough.a < 0.001)
        return float4(FogColor * 0.6 + tex2D(ScatterSampler, uv).rgb * ScatterStrength, 1);

    float4 albedoMetal = tex2D(AlbedoSampler, uv);
    float4 glow = tex2D(GlowSampler, uv);
    float3 light = tex2D(LightSampler, uv).rgb;

    float z = UnpackDepth(glow.a);
    float3 p = WorldPosition(uv, z);
    float3 n = normalize(normalRough.xyz * 2 - 1);

    // surfaces facing up catch more of the ambient light (y is down in the world)
    float hemi = lerp(0.55, 1.0, saturate(-n.y * 0.5 + 0.5));

    // ambient occlusion from the tile mask, only behind the block faces
    float behind = saturate((FrontZ - 2 - z) / 24);
    float ao = 1 - tex2Dlod(MaskSampler, float4((p.xy - MaskOrigin) / MaskSize, 0, 0)).g * AoStrength * behind;

    float fill = saturate(dot(n, -FillDirection));
    float3 diffuse = albedoMetal.rgb * (1 - albedoMetal.a * 0.6);

    float3 color = diffuse * (Ambient * hemi * ao + FillColor * fill) + light + glow.rgb * GlowBoost;

    // thicker air the further back the surface is
    float fog = 1 - exp(-FogDensity * (FrontZ - z + 40));
    color = lerp(color, FogColor, saturate(fog));

    // the glowing air goes on top of everything (half resolution, so it's soft anyway)
    color += tex2D(ScatterSampler, uv).rgb * ScatterStrength;

    return float4(color, 1);
}

// ---------------------------------------------------------------- wet floors

// floors (surfaces facing up) mirror the scene: bounce the view ray off the floor,
// step along it and take the colour where it first goes behind something
float4 ReflectPS(QuadOut input) : COLOR0
{
    float2 uv = input.TexCoord;
    float3 base = tex2D(SceneSampler, uv).rgb;
    float4 normalRough = tex2D(NormalSampler, uv);

    float3 n = normalize(normalRough.xyz * 2 - 1);
    float up = saturate((-n.y - 0.7) / 0.3) * step(0.001, normalRough.a);

    if (up <= 0)
        return float4(base, 1);

    float z = UnpackDepth(tex2D(GlowSampler, uv).a);
    float3 p = WorldPosition(uv, z);
    float3 d = normalize(p - float3(CameraCenter, CameraDistance));
    float3 r = float3(d.x, -d.y, d.z);

    float reach = (DepthRange.x + 40 - p.z) / min(r.z, -0.05);
    float2 hit = ScreenUV(p + r * reach);
    float found = 0;

    [unroll]
    for (int i = 1; i <= 8; i++)
    {
        float3 q = p + r * reach * (i / 8.0);
        float2 quv = ScreenUV(q);
        float sceneZ = UnpackDepth(tex2Dlod(GlowSampler, float4(quv, 0, 0)).a);
        float take = step(found, 0.5) * step(q.z, sceneZ + 2);
        hit = lerp(hit, quv, take);
        found = max(found, take);
    }

    float2 edge = saturate(min(hit, 1 - hit) * 8);
    float3 reflected = tex2Dlod(SceneSampler, float4(hit, 0, 0)).rgb;

    float4 albedoMetal = tex2D(AlbedoSampler, uv);
    float3 tint = lerp(float3(1, 1, 1), albedoMetal.rgb * 2, albedoMetal.a * 0.5);
    float fresnel = 0.04 + 0.96 * pow(1 - saturate(dot(-d, n)), 5);
    float smooth = 1 - normalRough.a;
    float amount = Wetness * up * fresnel * smooth * smooth * edge.x * edge.y;

    return float4(lerp(base, reflected * tint, saturate(amount)), 1);
}

float4 BrightPS(QuadOut input) : COLOR0
{
    // 4 taps: this pass also halves the size
    float2 o = TexelSize * 0.5;
    float3 c = tex2D(SceneSampler, input.TexCoord + float2(-o.x, -o.y)).rgb
             + tex2D(SceneSampler, input.TexCoord + float2(o.x, -o.y)).rgb
             + tex2D(SceneSampler, input.TexCoord + float2(-o.x, o.y)).rgb
             + tex2D(SceneSampler, input.TexCoord + float2(o.x, o.y)).rgb;
    c *= 0.25;
    return float4(max(c - Threshold, 0), 1);
}

float4 BlurPS(QuadOut input) : COLOR0
{
    float2 offset = BlurDirection * TexelSize;
    float3 c = tex2D(SceneSampler, input.TexCoord).rgb * 0.227;
    c += (tex2D(SceneSampler, input.TexCoord + offset * 1.384).rgb + tex2D(SceneSampler, input.TexCoord - offset * 1.384).rgb) * 0.316;
    c += (tex2D(SceneSampler, input.TexCoord + offset * 3.230).rgb + tex2D(SceneSampler, input.TexCoord - offset * 3.230).rgb) * 0.070;
    return float4(c, 1);
}

float3 Aces(float3 x)
{
    return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14));
}

float4 FinalPS(QuadOut input) : COLOR0
{
    float2 uv = input.TexCoord;

    // heat haze: the picture wobbles, more where it's bright (bloom says where)
    float3 bloomHere = tex2D(BloomSampler, uv).rgb;
    float2 wobble = tex2D(HazeSampler, uv * float2(3, 1.7) + float2(0, Time * 0.08)).rg - 0.5;
    float hot = saturate(dot(bloomHere, float3(0.33, 0.33, 0.33)) * 3 + 0.25);
    uv += wobble * HazeStrength * 0.006 * hot;

    float3 c = tex2D(SceneSampler, uv).rgb + tex2D(BloomSampler, uv).rgb * BloomStrength;
    c = Aces(c * Exposure);

    // colour grade
    c = c * Gain + Lift;
    float luma = dot(c, float3(0.2126, 0.7152, 0.0722));
    c = lerp(float3(luma, luma, luma), c, Saturation);

    // darker corners
    float2 d = uv - 0.5;
    c *= 1 - dot(d, d) * Vignette;

    return float4(saturate(c), 1);
}

technique Light { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL LightPS(); } };
technique LightNoShadow { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL LightNoShadowPS(); } };
technique ScatterLow { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL ScatterLowPS(); } };
technique ScatterHigh { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL ScatterHighPS(); } };
technique Reflect { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL ReflectPS(); } };
technique Composite { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL CompositePS(); } };
technique Bright { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL BrightPS(); } };
technique Blur { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL BlurPS(); } };
technique Final { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL FinalPS(); } };
