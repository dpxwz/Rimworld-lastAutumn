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


layout(set = 2, binding = 3) uniform sampler2D _Wind;

// SetPixels32 converts the south-first game grid to top-first texture rows.
vec2 flowPosition(float timeSec, out vec4 flow)
{
    vec2 uv = vWorldXZ / vec2(textureSize(_Wind, 0));
    flow = texture(_Wind, vec2(uv.x, 1.0 - uv.y));
    float bend = (flow.g * 255.0 - 128.0) / 127.0;
    vec2 p = vWorldXZ;
    float roll = sin(p.x * 1.65 + p.y * 0.7 + timeSec * 4.5);
    // Rotate snow around exposed corners, reversing spin across the wake.
    float phase = timeSec * 3.6 + dot(p, vec2(0.9, 1.2));
    p += vec2(abs(bend) * cos(phase), bend * sin(phase)) * 0.46;
    p.y -= bend * (1.1 + roll * 0.48);
    p.x += flow.b * (0.7 + 0.38 * roll) + abs(bend) * cos(p.y * 2.0 + timeSec * 3.5) * 0.5;
    return p;
}

// x = clearing, y = warm rim. Shift the core downwind and compress its leading face.
vec2 dome(vec4 h, vec2 p, float gust, float ripple)
{
    if (h.w < 0.001 || h.z < 0.1) return vec2(0.0);
    vec2 q = (p - h.xy) / h.z;
    if (dot(q,q) > 3.24) return vec2(0.0);
    vec2 axis = vec2(0.985, 0.173);
    float along = dot(q, axis);
    float side = dot(q, vec2(-axis.y, axis.x));
    float pressure = 0.10 + gust * gust * 0.28;
    float r = length(vec2(along / (1.0 - pressure * sign(along)), side * (1.0 + 0.1 * gust)));
    r += ripple * (0.035 + h.w * 0.035) + 0.03 * sin(side * 9.0 + u._GustParams.y * 2.6);
    float rim = smoothstep(0.52, 0.85, r) * (1.0 - smoothstep(0.85, 1.10, r));
    return h.w * vec2(1.0 - smoothstep(0.35, 1.04, r), rim);
}

vec2 thermalField(float gust, float ripple)
{
    vec2 heat = vec2(0.0);
    if (u._GustParams.w < 0.5) return heat;
    heat = max(heat, dome(u._Heat0, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat1, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat2, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat3, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat4, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat5, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat6, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat7, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat8, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat9, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat10, vWorldXZ, gust, ripple));
    heat = max(heat, dome(u._Heat11, vWorldXZ, gust, ripple));
    heat.y *= 1.0 - smoothstep(0.5, 0.9, heat.x);
    return heat;
}

void main()
{
    float gust = clamp(u._GustParams.x, 0.0, 1.0);
    float timeSec = u._GustParams.y;
    float intensity = u._GustParams.z;
    vec4 flow;
    vec2 p = flowPosition(timeSec, flow);

    // Dual-layer turbulent wind-sheared whiteout mist with subtle domain warp
    vec2 uv2 = p * u._Pan1.zw + u._Pan1.xy;
    vec4 m2 = texture(_MainTex2, uv2);

    vec2 warp = vec2((m2.a - 0.5) * 0.085, (m2.r - 0.5) * 0.055);
    vec2 heat = thermalField(gust, m2.a * 2.0 - 1.0);
    warp += heat.y * vec2(sin(p.y * 3.4 + timeSec * 4.0), cos(p.x * 2.5 + timeSec * 5.0)) * 0.021;
    vec2 uv1 = p * u._Pan0.zw + u._Pan0.xy + warp;
    vec4 m1 = texture(_MainTex, uv1);

    float billow = clamp(m1.a * 0.60 + m2.a * 0.40, 0.0, 1.0);
    float baseDensity = mix(0.42, 1.00, billow);
    float gustDensity = baseDensity * mix(0.84, 1.24, gust);

    gustDensity *= (1.0 - 0.59 * flow.r) * (1.0 + 0.52 * flow.b + 0.15 * flow.a);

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
        float crestBand = exp(-pow(abs(signedDist) / (wallWidth * 0.42), 2.0));
        wallCrest = crestBand * u._SnowWall.z * (0.55 + 0.45 * billow);
    }

    float clearMask = heat.x;
    float warmHalo = heat.y;

    // Mist color: pale glacial whiteout tinted subtly warm at active thermal clearings
    vec3 mistRgb = u._Color.rgb * mix(0.90, 1.06, billow);
    mistRgb = mix(mistRgb, vec3(0.95, 0.98, 1.00), clamp(wallCrest * 0.65, 0.0, 0.65));
    mistRgb = mix(mistRgb, u._WarmColor.rgb, clamp(warmHalo * 0.68, 0.0, 0.68));

    float alpha = (gustDensity * wallCoverage + wallCrest * 0.58) * u._Color.a * intensity;
    // Heat zones carve out up to 78% of the blinding whiteout veil while leaving a subtle warm shimmer
    alpha *= (1.0 - clearMask * 0.78);
    alpha += warmHalo * u._Color.a * 0.35 * wallCoverage * intensity;

    outColor = vec4(mistRgb, clamp(alpha, 0.0, 0.86));
}
