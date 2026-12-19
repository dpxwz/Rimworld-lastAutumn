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

// Small rooms should still have an exposed center before deep freeze.
// The wall field saturates at 4 tiles, so the final stage reaches large halls too.
float spread(float f)
{
    return .85 * f + 1.35 * max(0.0, f - .20) + .95 * max(0.0, f - .45)
         + 8.65 * max(0.0, f - .75);
}

void main()
{
    float f = vColor.r;
    float d = vColor.g * 4.0;
    float pixel = max(fwidth(vUv.x), fwidth(vUv.y));
    float detail = 1.0 - smoothstep(.022, .085, pixel);
    float reach = spread(f);
    if (f < .01 || d > reach + .72) discard;

    // Rotate the fields independently so the banks don't follow the tile grid.
    vec2 p = mat2(.8, -.6, .6, .8) * vUv;
    float drift = field(p * 1.52);
    vec2 q = mat2(.96, .28, -.28, .96) * p + vec2(drift, -drift) * .19;
    float grain = field(q * 5.8);
    float edge = reach - d + .65 * (drift - .5) + .31 * (grain - .5);
    float rim = 1.0 - smoothstep(.0, .38, d);
    float deep = smoothstep(.75, 1.0, f);
    float fringe = max(rim, (1.0 - smoothstep(.0, .34, abs(edge))) * (1.0 - deep));
    float crystal = 0.0;
    if (fringe * detail > .01)
    {
        // Thin intersecting ice grains confined to the advancing edge and wall foot.
        float a = field(p * vec2(10.0, 31.0) + grain * 1.3);
        float b = field(q * vec2(33.0, 11.0) - grain * 1.5);
        crystal = smoothstep(.60, .82, max(a, b)) * fringe * detail;
    }
    float cover = smoothstep(-.105, .13, edge + .06 * crystal) * smoothstep(.01, .19, f);
    float bank = smoothstep(.36, .76, drift * .65 + grain * .35);
    // Keep the center translucent and blue under the vanilla warm lighting pass.
    vec3 col = mix(vec3(.32, .71, 1.0), vec3(.15, .53, .93), smoothstep(.20, 1.0, f));
    float light = .15 * bank + .18 * rim + .09 * fringe + .39 * crystal;
    col = mix(col, vec3(.70, .92, 1.0), min(1.0, light));
    float alpha = .28 + .185 * f + .065 * deep + .075 * bank + .115 * rim + .16 * crystal;
    outColor = vec4(col, cover * min(.73, alpha)) * uMaterial._Color;
}
