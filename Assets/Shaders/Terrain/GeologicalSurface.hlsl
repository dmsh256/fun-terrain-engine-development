#ifndef STOLEN_SUN_GEOLOGICAL_SURFACE_INCLUDED
#define STOLEN_SUN_GEOLOGICAL_SURFACE_INCLUDED

float GeologicalHash(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float GeologicalValueNoise(float3 p)
{
    float3 q = floor(p);
    float3 f = smoothstep(0.0, 1.0, frac(p));
    return lerp(
        lerp(lerp(GeologicalHash(q), GeologicalHash(q+float3(1,0,0)), f.x),
             lerp(GeologicalHash(q+float3(0,1,0)), GeologicalHash(q+float3(1,1,0)), f.x), f.y),
        lerp(lerp(GeologicalHash(q+float3(0,0,1)), GeologicalHash(q+float3(1,0,1)), f.x),
             lerp(GeologicalHash(q+float3(0,1,1)), GeologicalHash(q+1), f.x), f.y), f.z);
}

// Fade each octave to its mean as a pixel approaches a noise cell.
// Skip unresolved samples entirely, including at grazing angles.
float GeologicalNoise(float3 p, float cellsPerPixel)
{
    float value = 0.5;
    [branch] if (cellsPerPixel < 1.0)
        value = lerp(GeologicalValueNoise(p), 0.5, smoothstep(0.35, 1.0, cellsPerPixel));
    return value;
}

float GeologicalPixelSize(float3 dx, float3 dy)
{
    return sqrt(max(dot(dx, dx), dot(dy, dy)));
}

// Palette is authored in gamma space. Each caller handles its lighting space.
float3 WeatheredStone(float3 p, float up, float pixelSize, float mossSuitability, out float relief)
{
    float patches = GeologicalNoise(p * 0.64, pixelSize * 0.64);
    // Elongated mineral pockets break up the tilted beds along the fall line.
    float veins = GeologicalNoise(p * float3(2.6, 0.85, 2.6) + patches, pixelSize * 2.6);
    float dip = dot(p.xz, float2(0.13, -0.09)) + 0.48 * patches + 0.13 * veins;
    float beds = GeologicalNoise(float3(p.x, p.y + dip, p.z) * float3(1.8, 4, 1.8), pixelSize * 4);
    float grit = GeologicalNoise(p * 12, pixelSize * 12)
               + 0.55 * GeologicalNoise(p * 34, pixelSize * 34);
    float tone = saturate(0.72 * patches + 0.33 * veins + 0.14 * beds + 0.4 * grit - 0.46);
    // Centered height in texture space. Moss and biome colours never affect relief.
    relief = 0.065 * (veins - 0.5) + 0.023 * (beds - 0.5) + 0.011 * (grit - 0.775);
    float3 color = lerp(float3(0.12, 0.155, 0.19), float3(0.68, 0.69, 0.64), tone);
    // Require both a shelf and a damp patch. A flat surface alone stays bare.
    float shelf = smoothstep(0.66, 0.92, up);
    float damp = 0.75 * patches + 0.25 * veins + 0.16 * (grit - 0.775);
    float moss = mossSuitability * shelf * smoothstep(0.56, 0.76, damp);
    return lerp(color, float3(0.24, 0.31, 0.092) * (grit + 0.35), moss);
}

// Recover the surface gradient without mesh tangents. Take derivatives outside
// the rock coverage branch and bound the slope near silhouettes.
float3 GeologicalNormal(float3 n, float3 dx, float3 dy, float relief, float coverage)
{
    float3 u = cross(dy, n);
    float3 v = cross(n, dx);
    float det = dot(dx, u);
    float3 gradient = (ddx(relief) * u + ddy(relief) * v) * sign(det);
    gradient /= max(max(abs(det), 1e-10), length(gradient) * 1.6);
    return normalize(n - coverage * gradient);
}

// The standalone preview uses UnityCG and has no biome texture array.
#if defined(TEXTURE2D_ARRAY_PARAM)
// Build once per fragment, before branching on biome or material weights.
// Explicit gradients keep mip selection stable at blend boundaries.
struct GeologicalSurface
{
    float3 position;
    float3 dx;
    float3 dy;
    float3 projection;
    float cover;
};

GeologicalSurface GetGeologicalSurface(float3 worldPosition, float3 normalWS, float scale)
{
    GeologicalSurface s;
    s.position = worldPosition * scale;
    s.dx = ddx(s.position);
    s.dy = ddy(s.position);

    float3 weights = normalWS * normalWS;
    weights *= weights;
    // Drop negligible axes and renormalize so the blend never darkens the rock.
    weights = max(weights - 0.002, 0.0);
    s.projection = weights / max(dot(weights, float3(1,1,1)), 1e-5);

    // Only upward-facing shelves pick up a little of the local ground cover.
    s.cover = 0.18 * smoothstep(0.65, 0.96, normalWS.y);
    return s;
}

half3 SampleGeologicalPlane(TEXTURE2D_ARRAY_PARAM(albedo, albedoSampler),
                            int slice, float2 uv, float2 dx, float2 dy)
{
    return SAMPLE_TEXTURE2D_ARRAY_GRAD(albedo, albedoSampler, uv, slice, dx, dy).rgb;
}

half3 SampleGeologicalRock(TEXTURE2D_ARRAY_PARAM(albedo, albedoSampler),
                           int slice, GeologicalSurface s)
{
    half3 rock = 0;
    if (s.projection.x > 0)
        rock += s.projection.x * SampleGeologicalPlane(TEXTURE2D_ARRAY_ARGS(albedo, albedoSampler),
            slice, s.position.zy, s.dx.zy, s.dy.zy);
    if (s.projection.y > 0)
        rock += s.projection.y * SampleGeologicalPlane(TEXTURE2D_ARRAY_ARGS(albedo, albedoSampler),
            slice, s.position.xz, s.dx.xz, s.dy.xz);
    if (s.projection.z > 0)
        rock += s.projection.z * SampleGeologicalPlane(TEXTURE2D_ARRAY_ARGS(albedo, albedoSampler),
            slice, s.position.xy, s.dx.xy, s.dy.xy);
    return rock;
}

#endif
#endif
