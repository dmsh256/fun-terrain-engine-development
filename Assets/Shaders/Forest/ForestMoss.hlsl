#ifndef STOLEN_SUN_FOREST_MOSS
#define STOLEN_SUN_FOREST_MOSS

float MossHash(float2 cell)
{
    float3 p = frac(cell.xyx * float3(.1031, .1030, .0973));
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}
float MossNoise(float2 uv)
{
    float2 cell = floor(uv);
    float2 f = smoothstep(0.0, 1.0, frac(uv));
    return lerp(lerp(MossHash(cell), MossHash(cell + float2(1,0)), f.x),
                lerp(MossHash(cell + float2(0,1)), MossHash(cell + 1), f.x), f.y);
}

// Pattern in metres. Suppress detail as it falls below a pixel.
half3 ForestMoss(float2 uv, float pixel)
{
    float clumps = MossNoise(uv * 19);
    float tips = MossNoise(uv * 86 + clumps * 1.6);
    float flecks = MossNoise(uv * 210);
    float pattern = .75 * (clumps - .5) * saturate(1 - pixel * 19)
                  + .98 * (tips - .5) * saturate(1 - pixel * 86)
                  + .75 * (flecks - .5) * saturate(1 - pixel * 210);
    return clamp(.88 + pattern * half3(1.25, 1, .68), .32, 1.65);
}
#endif
