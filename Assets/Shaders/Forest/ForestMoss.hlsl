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
#if defined(_ROOT_MOSS)
// Perturb the surface normal from the screen-space gradient of a height in metres.
half3 RootMoss(float3 position, inout half3 normal, half3 bark)
{
    float3 dx = ddx(position), dy = ddy(position);
    float pixel = max(length(dx), length(dy));
    float2 uv = position.xz;
    float islands = MossNoise(uv * 1.7);
    float lobes = MossNoise(uv * 7.5 + islands);
    float tufts = lerp(.5, MossNoise(uv * 25 + lobes), saturate(1 - pixel * 25));
    float growth = .54 * islands + .29 * lobes + .17 * tufts
                 + .23 * (normal.y - .68);
    float edge = .016 + min(.15, .5 * fwidth(growth));
    half cover = smoothstep(.47 - edge, .47 + edge, growth);
    float cushion = smoothstep(.43, .64, growth);
    float height = cushion * (.012 + .009 * tufts);
    float3 across = cross(dy, normal);
    float3 along = cross(normal, dx);
    float det = dot(dx, across);
    float3 gradient = ddx(height) * across + ddy(height) * along;
    normal = normalize(normal - gradient * sign(det) / max(abs(det), 1e-9) * saturate(1 - pixel * 14));

    half3 albedo = bark * (1 - .24 * smoothstep(.38, .47, growth));
    UNITY_BRANCH if (cover > 0)
    {
        half3 shade = half3(.043, .054, .017);
        half3 sun = half3(.225, .221, .049);
        half3 lichen = half3(.32, .347, .216);
        #ifdef UNITY_COLORSPACE_GAMMA
            shade = LinearToSRGB(shade);
            sun = LinearToSRGB(sun);
            lichen = LinearToSRGB(lichen);
        #endif
        // Fade fine detail on steep flanks where planar mapping would stretch it.
        half3 detail = ForestMoss(uv, pixel / max(.2, normal.y));
        half tips = smoothstep(.34, .89, .6 * tufts + .4 * cushion);
        half3 moss = lerp(shade, sun, tips) * detail;
        // Pale colonies break up the edges of the cushions at close range.
        half spots = smoothstep(.66, .81, MossNoise(uv * 46 + tufts) + .26 * (detail.g - .9));
        spots *= smoothstep(.45, .72, lobes) * saturate(normal.y - pixel * 42);
        moss = lerp(moss, lichen * detail, spots);
        albedo = lerp(albedo, moss, cover);
    }
    return albedo;
}
#endif
#endif
