#version 450

layout(location = 0) in vec2 vWorldXZ;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;      // @color @default = vec4(0.84, 0.90, 0.96, 0.56)
    vec4 _WarmColor;  // @color @default = vec4(1.00, 0.66, 0.30, 1.00)
    vec4 _Pan0;       // @default = vec4(0.0, 0.0, 0.030, 0.040)
    vec4 _Pan1;       // @default = vec4(0.0, 0.0, 0.017, 0.022)
    vec4 _GustParams; // @default = vec4(0.25, 0.0, 1.0, 1.0)
    vec4 _SnowWall;   // @default = vec4(-9999.0, 22.0, 0.0, 1.0)
    vec4 _Heat0;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat1;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat2;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat3;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat4;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat5;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat6;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat7;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat8;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat9;      // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat10;     // @default = vec4(0.0, 0.0, 0.0, 0.0)
    vec4 _Heat11;     // @default = vec4(0.0, 0.0, 0.0, 0.0)
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex;
layout(set = 2, binding = 2) uniform sampler2D _MainTex2;

void evalHeatZone(vec4 h, vec2 worldXZ, float turb, float timeSec, inout float clearMask, inout float warmHalo)
{
    if (h.z <= 0.1 || h.w <= 0.001)
    {
        return;
    }

    vec2 delta = worldXZ - h.xy;
    // Slight downwind elongation of the heated steam plume (wind blows toward -X, -Z)
    delta.x *= 0.92;
    float dist = length(delta);
    float shimmer = (turb - 0.5) * 2.6 + sin(timeSec * 2.1 + dist * 0.55) * 0.35;
    float rNorm = (dist + shimmer) / h.z;

    // Inner clear core pushes back the whiteout fog organically
    float clearing = (1.0 - smoothstep(0.28, 1.04, rNorm)) * h.w;
    clearMask = max(clearMask, clearing);

    // Warm orange-amber thermal rim where hot updraft meets the freezing whiteout wall
    float rimInner = smoothstep(0.16, 0.62, rNorm);
    float rimOuter = 1.0 - smoothstep(0.58, 1.18, rNorm);
    float halo = rimInner * rimOuter * h.w;
    warmHalo = max(warmHalo, halo);
}

void main()
{
    float gust = clamp(u._GustParams.x, 0.0, 1.0);
    float timeSec = u._GustParams.y;
    float intensity = u._GustParams.z;
    float heatEnabled = u._GustParams.w;

    // Dual-layer turbulent wind-sheared whiteout mist with subtle domain warp
    vec2 uv2 = vWorldXZ * u._Pan1.zw + u._Pan1.xy;
    vec4 m2 = texture(_MainTex2, uv2);

    vec2 warp = vec2((m2.a - 0.5) * 0.085, (m2.r - 0.5) * 0.055);
    vec2 uv1 = vWorldXZ * u._Pan0.zw + u._Pan0.xy + warp;
    vec4 m1 = texture(_MainTex, uv1);

    float billow = clamp(m1.a * 0.60 + m2.a * 0.40, 0.0, 1.0);
    float baseDensity = mix(0.42, 1.00, billow);
    float gustDensity = baseDensity * mix(0.84, 1.24, gust);

    // Snow-wall arrival / retreat front sweep across the map
    float wallCoverage = 1.0;
    float wallCrest = 0.0;
    if (u._SnowWall.z > 0.001)
    {
        float wallWidth = max(u._SnowWall.y, 2.0);
        // Diagonal turbulent snow front advancing with the wind
        float raggedFront = u._SnowWall.x
            + (m1.a - 0.5) * 18.0
            + (m2.a - 0.5) * 10.0
            + vWorldXZ.y * 0.16;

        // Arriving (+1): storm covers x >= front as front moves E->W; retreating (-1): inverse
        float signedDist = (u._SnowWall.w >= 0.0)
            ? (vWorldXZ.x - raggedFront)
            : (raggedFront - vWorldXZ.x);

        float sweepMask = smoothstep(-wallWidth * 0.45, wallWidth * 0.55, signedDist);
        wallCoverage = mix(1.0, sweepMask, u._SnowWall.z);

        // Dense billowing wall crest right at the leading edge
        float crestBand = exp(-pow(signedDist / (wallWidth * 0.42), 2.0));
        wallCrest = crestBand * u._SnowWall.z * (0.55 + 0.45 * billow);
    }

    // Energy Tower & Steam Hub thermal fog-clearing + warm rim
    float clearMask = 0.0;
    float warmHalo = 0.0;
    if (heatEnabled > 0.5)
    {
        evalHeatZone(u._Heat0,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat1,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat2,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat3,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat4,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat5,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat6,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat7,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat8,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat9,  vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat10, vWorldXZ, billow, timeSec, clearMask, warmHalo);
        evalHeatZone(u._Heat11, vWorldXZ, billow, timeSec, clearMask, warmHalo);
    }

    // Mist color: pale glacial whiteout tinted subtly warm at active thermal clearings
    vec3 mistRgb = u._Color.rgb * mix(0.90, 1.06, billow);
    mistRgb = mix(mistRgb, vec3(0.95, 0.98, 1.00), clamp(wallCrest * 0.65, 0.0, 0.65));
    mistRgb = mix(mistRgb, u._WarmColor.rgb, clamp(warmHalo * 0.46, 0.0, 0.46));

    float alpha = (gustDensity * wallCoverage + wallCrest * 0.58) * u._Color.a * intensity;
    // Heat zones carve out up to 78% of the blinding whiteout veil while leaving a subtle warm shimmer
    alpha *= (1.0 - clearMask * 0.78);
    alpha += warmHalo * 0.10 * wallCoverage * intensity;

    outColor = vec4(mistRgb, clamp(alpha, 0.0, 0.86));
}
