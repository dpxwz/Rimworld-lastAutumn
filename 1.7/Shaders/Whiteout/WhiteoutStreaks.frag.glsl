#version 450

layout(location = 0) in vec2 vWorldXZ;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;      // @color @default = vec4(0.90, 0.95, 1.00, 0.50)
    vec4 _Pan0;       // @default = vec4(0.0, 0.0, 0.052, 0.068)
    vec4 _Pan1;       // @default = vec4(0.0, 0.0, 0.088, 0.112)
    vec4 _GustParams; // @default = vec4(0.25, 0.0, 1.0, 1.0)
    vec4 _SnowWall;   // @default = vec4(-9999.0, 22.0, 0.0, 1.0)
    vec4 _Heat0;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex;
layout(set = 2, binding = 2) uniform sampler2D _MainTex2;

void main()
{
    float gust = clamp(u._GustParams.x, 0.0, 1.0);
    float intensity = u._GustParams.z;
    float heatEnabled = u._GustParams.w;

    vec2 uv0 = vWorldXZ * u._Pan0.zw + u._Pan0.xy;
    vec2 uv1 = vWorldXZ * u._Pan1.zw + u._Pan1.xy;

    vec4 s0 = texture(_MainTex, uv0);
    vec4 s1 = texture(_MainTex2, uv1);

    float streakAlpha = clamp(s0.a * 0.65 + s1.a * 0.55, 0.0, 1.0);
    streakAlpha *= mix(0.68, 1.38, gust);

    // Clip to the advancing / retreating snow wall front
    float wallCoverage = 1.0;
    if (u._SnowWall.z > 0.001)
    {
        float wallWidth = max(u._SnowWall.y, 2.0);
        float front = u._SnowWall.x + vWorldXZ.y * 0.16 + (s0.a - 0.5) * 10.0;
        float signedDist = (u._SnowWall.w >= 0.0)
            ? (vWorldXZ.x - front)
            : (front - vWorldXZ.x);
        float sweepMask = smoothstep(-wallWidth * 0.25, wallWidth * 0.35, signedDist);
        wallCoverage = mix(1.0, sweepMask, u._SnowWall.z);
    }

    // Energy Tower core updraft slightly deflects / thins horizontal blowing streaks
    float towerDeflect = 1.0;
    if (heatEnabled > 0.5 && u._Heat0.z > 0.1 && u._Heat0.w > 0.001)
    {
        float dist = length(vWorldXZ - u._Heat0.xy);
        float core = (1.0 - smoothstep(0.15, 0.85, dist / u._Heat0.z)) * u._Heat0.w;
        towerDeflect = 1.0 - core * 0.58;
    }

    vec3 rgb = mix(u._Color.rgb, vec3(0.96, 0.99, 1.00), s1.a * 0.35);
    float finalAlpha = clamp(streakAlpha * wallCoverage * towerDeflect * u._Color.a * intensity, 0.0, 0.78);
    outColor = vec4(rgb, finalAlpha);
}
