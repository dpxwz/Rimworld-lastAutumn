#version 450

layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;       // @color @default = vec4(0.86, 0.93, 1.00, 0.85)
    vec4 _FrostParams; // @default = vec4(1.0, 0.25, 0.0, 0.35)
    vec4 _Ice;         // @default = vec4(0.0, 0.0, 1.78, 0.0)
    vec4 _StreakPan;   // @default = vec4(0.0, 0.0, 1.35, 1.05)
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex;
layout(set = 2, binding = 2) uniform sampler2D _StreakTex;

float seed(vec2 cell)
{
    vec3 v = fract(cell.xyx * vec3(0.1031, 0.1030, 0.0973));
    v += dot(v, v.yzx + 33.33);
    return fract((v.x + v.y) * v.z);
}

// Fold six arms into a single 30-degree sector, then grow paired side branches.
float crystal(vec2 p, float growth, float aa)
{
    vec2 cell = floor(p);
    float id = seed(cell);
    vec2 q = fract(p) - 0.5 + (vec2(id, seed(cell + 7.3)) - 0.5) * 0.22;
    float radius = length(q);
    float angle = mod(atan(q.y, q.x) + id * 4.0, 1.047198) - 0.523599;
    vec2 arm = radius * vec2(cos(angle), abs(sin(angle)));
    float tip = (0.23 + 0.15 * id) * smoothstep(id * 0.48, 0.55 + id * 0.45, growth);
    float branch = abs(mod(arm.x - arm.y * 0.57735 + 0.035, 0.07) - 0.035);
    float dist = min(arm.y, max(branch, arm.y - (tip - arm.x) * 0.65));
    return (1.0 - smoothstep(0.003, 0.009 + aa, dist)) *
           (1.0 - smoothstep(tip * 0.82, tip + aa, radius)) * smoothstep(0.0, 0.08, tip);
}

void main()
{
    float frostOpacity = clamp(u._FrostParams.x, 0.0, 1.2);
    float gust = clamp(u._FrostParams.y, 0.0, 1.0);
    float creep = clamp(u._FrostParams.z, 0.0, 1.0);
    float fgStreakOpacity = clamp(u._FrostParams.w, 0.0, 1.0);

    // Subtle inward breathing of the frost vignette during peak gusts
    float growth = u._Ice.y;
    float scale = 0.98 + growth * 0.06 + creep * 0.025;
    vec2 frostUv = (vUv - vec2(0.5)) * scale + vec2(0.5);
    vec4 frost;

    // Ultra-subtle foreground out-of-focus wind streaks biased away from center
    vec2 centered = (vUv - vec2(0.5)) * 2.0;
    float edgeBias = smoothstep(0.32, 1.15, length(centered));
    vec2 sUv = vUv * u._StreakPan.zw + u._StreakPan.xy;
    float edge = max(abs(centered.x), abs(centered.y));
    float border = smoothstep(0.97 - growth * 0.23, 1.02, edge);
    vec2 p = vUv * vec2(u._Ice.z, 1.0) * 8.0;
    float aa = max(fwidth(p.y), 0.002);
    float ice = 0.0;
    if (border > 0.0)
    {
        float g = growth * (0.65 + 0.45 * border);
        ice = max(crystal(p, g, aa), 0.65 * crystal(p * 1.85 + 3.71, g, aa * 1.85)) * border;
    }
    // Refract the two foreground layers, keeping map labels and controls undistorted.
    float melt = 0.0;
    float impact = 0.0;
    if (edge > 0.70)
    {
        // Thin, uneven runnels and occasional short-lived ice chips at the periphery.
        float lane = p.x * 4.5;
        float id = seed(vec2(floor(lane), 3.0));
        float drop = fract(p.y * 0.68 + id + u._Ice.x * (0.28 + 0.24 * id));
        vec2 bead = vec2(fract(lane) - 0.5 + 0.08 * sin(p.y * 4.0 + id), (drop - 0.5) * 1.8);
        melt = (1.0 - smoothstep(0.015, 0.085, length(bead))) * step(0.55, id) * u._Ice.w * edgeBias;
        vec2 tile = floor(p * 1.6);
        float age = u._Ice.x * 1.8 + seed(tile);
        vec2 chip = fract(p * 1.6) - 0.5 + (seed(tile + floor(age)) - 0.5) * 0.65;
        impact = (1.0 - smoothstep(0.01, 0.055, length(chip))) * (1.0 - smoothstep(0.0, 0.4, fract(age)))
            * smoothstep(0.68, 0.98, gust) * edgeBias;
    }
    ice += melt * 0.55;
    vec2 normal = clamp(vec2(dFdx(ice), dFdy(ice)) * 2.0, -1.0, 1.0);
    vec2 offset = normal * vec2(0.009 / u._Ice.z, 0.009);
    frost = texture(_MainTex, clamp(frostUv + offset, 0.0, 1.0));
    vec4 fgStreak = texture(_StreakTex, sUv + offset * 2.5);
    float sparkle = pow(max(0.0, sin(dot(p, vec2(3.1, 2.5)) + u._Ice.x * 1.8)), 8.0);
    float glint = impact * 0.8 + ice * (0.55 + 0.35 * sparkle) + 0.22 * max(0.0, normal.x - normal.y);
    float fgAlpha = fgStreak.a * edgeBias * fgStreakOpacity * mix(0.28, 1.0, gust);

    float frostAlpha = (frost.a * mix(0.24, 1.0, growth) + glint) * frostOpacity;
    float totalAlpha = clamp(frostAlpha + fgAlpha * (1.0 - frostAlpha * 0.5), 0.0, 0.72);

    vec3 rgb = mix(frost.rgb, vec3(0.93, 0.97, 1.00), clamp(fgAlpha * 1.6, 0.0, 1.0)) * u._Color.rgb;
    rgb = mix(rgb, vec3(0.82, 0.94, 1.0), clamp(glint + 0.18 * normal.x, 0.0, 1.0));
    outColor = vec4(rgb, totalAlpha * u._Color.a);
}
