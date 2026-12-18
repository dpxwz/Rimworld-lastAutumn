#version 450
layout(location = 0) in vec4 vColor; // red: frost amount, green: wall distance / 4
layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
} uMaterial;

float hash(vec2 p)
{
    vec3 q = fract(p.xyx * vec3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float field(vec2 p)
{
    vec2 i = floor(p);
    vec2 f = smoothstep(vec2(0), vec2(1), fract(p));
    return mix(mix(hash(i), hash(i + vec2(1,0)), f.x),
               mix(hash(i + vec2(0,1)), hash(i + vec2(1,1)), f.x), f.y);
}

// A tapered spine with paired oblique barbs. Fade detail at strategic zoom.
float fern(vec2 p, float aa)
{
    vec2 id = floor(p);
    vec2 q = fract(p) - .5;
    q.x *= hash(id) < .5 ? -1.0 : 1.0;
    q.x += q.y * .42;
    float width = max(0.0, .23 - abs(q.y) * .55);
    float rib = abs(fract((q.y - abs(q.x) * .83) * 6.0) - .5) / 6.0;
    float line = min(abs(q.x), max(rib, abs(q.x) - width));
    return (1.0 - smoothstep(.009, .019 + aa, line)) *
           (1.0 - smoothstep(.27, .43, abs(q.y))) * step(.42, hash(id + 13.0));
}

void main()
{
    float f = vColor.r;
    float d = vColor.g * 4.0;
    float pixel = max(fwidth(vUv.x), fwidth(vUv.y));
    float detail = 1.0 - smoothstep(.025, .09, pixel);
    float reach = 4.85 * f * f - .055;
    if (f < .01 || d > reach + .78) discard;

    vec2 p = vUv;
    float patches = field(p * 1.23);
    float grain = field(p * 5.4);
    float edge = reach - d + (patches - .5) * .83 + (grain - .5) * .36;
    float branches = fern(mat2(.8, -.6, .6, .8) * p * 1.46, pixel) * detail;
    float cover = smoothstep(-.10, .11, edge + .18 * branches) * smoothstep(.01, .17, f);
    float thick = smoothstep(.45, 1.0, f);
    float rim = 1.0 - smoothstep(.02, .36, d);
    float fleck = smoothstep(.64, .70, grain * .65 + patches * .35);
    vec3 col = mix(vec3(.87,.91,.89), vec3(.51,.68,.76), thick);
    float alpha = .24 + .16 * f + .11 * rim + .06 * fleck;
    float highlight = .43 * rim + .23 * fleck + .72 * branches;

    // Broken angular seams in the deepest ice only.
    if (f > .75 && detail > .0)
    {
        vec2 q = mat2(.94, -.34, .34, .94) * p + .16 * (grain - .5);
        float seam = abs(fract(q.x * .54 + .32 * abs(fract(q.y * .72) - .5)) - .5);
        float crack = (1.0 - smoothstep(.005, .012 + pixel * .5, seam))
                    * smoothstep(.47, .69, patches) * detail * smoothstep(.75, 1.0, f);
        highlight += crack;
        alpha += .22 * crack;
    }
    col = mix(col, vec3(.94,.97,.96), min(1.0, highlight));
    outColor = vec4(col, cover * min(.64, alpha + .15 * branches)) * uMaterial._Color;
}
