// Lighting and post for the 2.5D renderer.
//   Light      one point light, drawn as a quad round its reach, added up
//   Composite  ambient + fill + lights + glow + fog -> HDR scene
//   Bright / Blur / Final   bloom and tonemapping down to the screen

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

texture AlbedoBuffer;
texture NormalBuffer;
texture GlowBuffer;
texture LightBuffer;
texture SceneBuffer;
texture BloomBuffer;
texture Mask;

sampler2D AlbedoSampler = sampler_state { Texture = <AlbedoBuffer>; MinFilter = Point; MagFilter = Point; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D NormalSampler = sampler_state { Texture = <NormalBuffer>; MinFilter = Point; MagFilter = Point; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D GlowSampler = sampler_state { Texture = <GlowBuffer>; MinFilter = Point; MagFilter = Point; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D LightSampler = sampler_state { Texture = <LightBuffer>; MinFilter = Point; MagFilter = Point; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D SceneSampler = sampler_state { Texture = <SceneBuffer>; MinFilter = Linear; MagFilter = Linear; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
sampler2D BloomSampler = sampler_state { Texture = <BloomBuffer>; MinFilter = Linear; MagFilter = Linear; MipFilter = None; AddressU = Clamp; AddressV = Clamp; };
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

    float shadow = shadows ? Shadow(p, n) : 1;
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

float4 CompositePS(QuadOut input) : COLOR0
{
    float2 uv = input.TexCoord;
    float4 normalRough = tex2D(NormalSampler, uv);

    // nothing drawn here (outside the level): just the fog
    if (normalRough.a < 0.001)
        return float4(FogColor * 0.6, 1);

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

    return float4(color, 1);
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
technique Composite { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL CompositePS(); } };
technique Bright { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL BrightPS(); } };
technique Blur { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL BlurPS(); } };
technique Final { pass P0 { VertexShader = compile VS_SHADERMODEL QuadVS(); PixelShader = compile PS_SHADERMODEL FinalPS(); } };
