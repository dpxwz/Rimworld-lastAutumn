#version 450

layout(location = 0) in vec2 vWorldXZ;
layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;        // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    float _GameSeconds; // global, set by TickManager
} u;
layout(set = 2, binding = 1) uniform sampler2D _MainTex;

void main()
{
    // Work in cells across the ten-cell quad. Only the outer haze fades at its edge.
    vec2 p = (vUv - 0.5) * 10.0;
    float r = length(p);
    if (r >= 5.0)
        discard;

    float t = u._GameSeconds + (vWorldXZ.x - p.x) * 0.71;
    float flicker = 1.0 + 0.060 * sin(17.0 * t) + 0.035 * sin(29.0 * t);
    vec2 curl = sin(p.yx * vec2(13.0, 19.0) + vec2(9.0, -11.0) * t);
    vec2 flame = p + 0.025 * curl + 0.014 * sin(31.0 * p.yx - 15.0 * t);

    // Overexpose only the peak of a continuous falloff. No solid disc or lens streak.
    float peak = 1.45 / (1.0 + 138.0 * dot(flame, flame));
    float scatter = 0.67 * exp(-2.2 * length(p + 0.042 * curl));
    float haze = 0.36 * exp(-0.60 * r);
    vec4 flash = texture(_MainTex, vUv);
    haze *= 0.94 + 0.12 * flash.r * flash.a;

    vec3 light = (vec3(peak) + vec3(1.0, 0.94, 0.82) * scatter) * flicker
        + vec3(1.0, 0.81, 0.61) * haze;
    light *= 1.0 - smoothstep(3.0, 5.0, r);
    outColor = vec4(light * u._Color.rgb, 1.0);
}
