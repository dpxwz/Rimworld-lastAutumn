#version 450

layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
} u;
layout(set = 2, binding = 1) uniform sampler2D _MainTex;

void main()
{
    vec2 p = abs(vUv * 2.0 - 1.0);
    float r = length(p);
    float edge = 1.0 - smoothstep(0.65, 1.0, r);

    // Keep the white center independent of the flash texture's opacity.
    float core = 1.0 - smoothstep(0.075, 0.15, length(p * vec2(1.0, 0.78)));
    float bloom = exp(-9.0 * r);
    float halo = exp(-3.8 * r) * edge;
    float glint = exp(-65.0 * p.y - 4.5 * p.x) * edge;
    vec4 flash = texture(_MainTex, vUv);

    vec3 light = vec3(core)
        + vec3(1.0, 0.88, 0.60) * (1.6 * bloom + 0.55 * glint)
        + vec3(1.0, 0.48, 0.12) * halo * (0.48 + 0.6 * flash.r * flash.a);
    outColor = vec4(light * u._Color.rgb, 1.0);
}
