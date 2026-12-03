#version 450

layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;       // @color @default = vec4(0.86, 0.93, 1.00, 0.85)
    vec4 _FrostParams; // @default = vec4(1.0, 0.25, 0.0, 0.35)
    vec4 _StreakPan;   // @default = vec4(0.0, 0.0, 1.35, 1.05)
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex;
layout(set = 2, binding = 2) uniform sampler2D _StreakTex;

void main()
{
    float frostOpacity = clamp(u._FrostParams.x, 0.0, 1.2);
    float gust = clamp(u._FrostParams.y, 0.0, 1.0);
    float creep = clamp(u._FrostParams.z, 0.0, 1.0);
    float fgStreakOpacity = clamp(u._FrostParams.w, 0.0, 1.0);

    // Subtle inward breathing of the frost vignette during peak gusts
    float scale = 1.0 - creep * 0.075;
    vec2 frostUv = (vUv - vec2(0.5)) * scale + vec2(0.5);
    vec4 frost = texture(_MainTex, clamp(frostUv, 0.0, 1.0));

    // Ultra-subtle foreground out-of-focus wind streaks biased away from center
    vec2 centered = (vUv - vec2(0.5)) * 2.0;
    float edgeBias = smoothstep(0.32, 1.15, length(centered));
    vec2 sUv = vUv * u._StreakPan.zw + u._StreakPan.xy;
    vec4 fgStreak = texture(_StreakTex, sUv);
    float fgAlpha = fgStreak.a * edgeBias * fgStreakOpacity * mix(0.28, 1.0, gust);

    float frostAlpha = frost.a * frostOpacity;
    float totalAlpha = clamp(frostAlpha + fgAlpha * (1.0 - frostAlpha * 0.5), 0.0, 0.72);

    vec3 rgb = mix(frost.rgb, vec3(0.93, 0.97, 1.00), clamp(fgAlpha * 1.6, 0.0, 1.0)) * u._Color.rgb;
    outColor = vec4(rgb, totalAlpha * u._Color.a);
}
