cbuffer Quad : register(b0)
{
    float4 Dest;      // x, y, width, height in stage pixels
    float4 Source;    // u, v, width, height of the used part of the texture
    float2 Stage;     // stage size in pixels
    float2 Extra;     // x: opacity, y: 1 for the right curtain half
    float4 Tint;
};

Texture2D Picture : register(t0);
SamplerState Smooth : register(s0);

struct Vertex { float4 Position : SV_POSITION; float2 Uv : TEXCOORD0; float2 Unit : TEXCOORD1; };

Vertex VsQuad(uint id : SV_VertexID)
{
    float2 unit = float2(id & 1, id >> 1);
    float2 pixel = Dest.xy + unit * Dest.zw;
    Vertex v;
    v.Position = float4(pixel.x / Stage.x * 2 - 1, 1 - pixel.y / Stage.y * 2, 0, 1);
    v.Uv = Source.xy + unit * Source.zw;
    v.Unit = unit;
    return v;
}

float4 PsPicture(Vertex v) : SV_TARGET
{
    return Picture.Sample(Smooth, v.Uv) * Extra.x;
}

// Cloth folds are drawn in the cloth's own coordinates, so they bunch up as the curtain opens.
float4 PsCurtain(Vertex v) : SV_TARGET
{
    float along = Extra.y > 0.5 ? 1 - v.Unit.x : v.Unit.x;
    float sway = 0.008 * sin(v.Unit.y * 2.6 + along * 11);
    float x = along + sway + 0.018 * sin(along * 17);
    float wide = 0.5 + 0.5 * cos(x * 6.2831853 * 6);
    float fine = 0.5 + 0.5 * cos(x * 6.2831853 * 13 + 1.3);
    float shade = 0.86 + 0.13 * wide + 0.04 * fine;
    shade *= lerp(1, 0.92, smoothstep(0.3, 1, v.Unit.y));
    shade *= lerp(1, 0.88, smoothstep(0.988, 1, along));
    return float4(Tint.rgb * shade, 1);
}
