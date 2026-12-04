#version 450

layout(location = 0) in vec4 vColor; // r = extraDepth (0..1), g = extremeWeight (0..1), b = bankSlope (0.5 = flat), a = coverage
layout(location = 1) in vec2 vUv;    // world XZ cell coordinates

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
} uMaterial;

// Precision-safe 2D hash (no sin-based banding at large map coordinates)
float hash21(vec2 p)
{
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float valueNoise(vec2 p)
{
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);

    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));

    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

// Wind-carved sastrugi height field aligned with Whiteout's E->W (-X, -Z) blizzard wind axis
float driftHeight(vec2 worldXZ)
{
    // Rotate ~14 degrees to align with Whiteout wind streaks
    const float c = 0.9703;
    const float s = 0.2419;
    vec2 windUv = vec2(worldXZ.x * c + worldXZ.y * s, -worldXZ.x * s + worldXZ.y * c);

    // Broad sculpted snowdrifts elongated along wind direction
    vec2 broadUv = vec2(windUv.x * 0.20, windUv.y * 0.56);
    float warp = (valueNoise(broadUv * 0.75 + vec2(11.3, 4.7)) - 0.5) * 0.85;
    float broad = valueNoise(broadUv + vec2(warp * 0.45, warp));

    // Sharper wind-packed sastrugi ripples
    vec2 ridgeUv = vec2(windUv.x * 0.48, windUv.y * 1.45);
    float n2 = valueNoise(ridgeUv + vec2(warp * 0.65, -warp * 0.35));
    float ridge = 1.0 - abs(n2 * 2.0 - 1.0); // creased snow crests
    ridge = ridge * ridge;

    // Fine frozen-crust grain
    float grain = valueNoise(worldXZ * 2.6 + vec2(3.1, 7.4));

    return broad * 0.55 + ridge * 0.33 + grain * 0.12;
}

void main()
{
    float extraDepth = vColor.r;
    float extremeWeight = vColor.g;
    float slope = (vColor.b - 0.5) * 2.0; // [-1, +1]: negative = shadow drop-off, positive = lit snow crest
    float coverage = vColor.a;

    if (coverage <= 0.004)
    {
        discard;
    }

    // Evaluate drift height and directional derivative (NW top-left light -> SE shadow)
    float h = driftHeight(vUv);
    float hOffset = driftHeight(vUv + vec2(-0.18, 0.22));
    float localRelief = clamp((h - hOffset) * 3.8, -1.0, 1.0);

    // Subtle wind-carved contour lines in Extreme snow so the 150%+ hazard zone reads immediately
    float ridgeCrest = smoothstep(0.60, 0.86, h);
    float troughDepth = 1.0 - smoothstep(0.20, 0.54, h);

    // Deep Snow (100% - 150%): cool pale glacial shadows with crisp wind-sculpted ripples
    vec3 deepTroughCol = vec3(0.73, 0.84, 0.94);
    vec3 deepMidCol    = vec3(0.87, 0.93, 0.98);
    vec3 deepCrestCol  = vec3(0.98, 0.995, 1.00);
    vec3 deepCol = mix(deepMidCol, deepTroughCol, troughDepth * 0.85);
    deepCol = mix(deepCol, deepCrestCol, ridgeCrest * 0.78);

    // Extreme Snow (150% - 200%): heavy arctic blue-slate troughs, dense packed drifts, stark bright crests
    vec3 extremeTroughCol = vec3(0.50, 0.68, 0.86);
    vec3 extremeMidCol    = vec3(0.73, 0.85, 0.95);
    vec3 extremeCrestCol  = vec3(0.99, 0.998, 1.00);
    vec3 extremeCol = mix(extremeMidCol, extremeTroughCol, troughDepth * 0.95);
    extremeCol = mix(extremeCol, extremeCrestCol, ridgeCrest * 0.88);

    vec3 snowCol = mix(deepCol, extremeCol, extremeWeight);

    // Apply directional sastrugi relief shading
    float reliefShade = localRelief * mix(0.08, 0.14, extremeWeight);
    snowCol += vec3(reliefShade * 0.72, reliefShade * 0.85, reliefShade);

    // Banked trench/ledge shading along snow-height boundaries (shoveled paths & tier steps)
    float bankShadow = clamp(-slope, 0.0, 1.0);
    float bankHighlight = clamp(slope, 0.0, 1.0);
    vec3 shadowTint = mix(vec3(0.62, 0.76, 0.90), vec3(0.42, 0.59, 0.79), extremeWeight);
    snowCol = mix(snowCol, shadowTint, bankShadow * mix(0.42, 0.68, extremeWeight));
    snowCol = mix(snowCol, vec3(1.0, 1.0, 1.0), bankHighlight * mix(0.32, 0.55, extremeWeight));

    // Crisp visual step-rim right along the 150% Extreme Snow boundary so players clearly see the danger edge
    float extremeRim = 4.0 * extremeWeight * (1.0 - extremeWeight);
    float rimNoise = 0.75 + 0.25 * h;
    snowCol = mix(snowCol, vec3(0.48, 0.66, 0.86), extremeRim * 0.38 * rimNoise);

    // Subtle crystalline frost sparkle on wind-packed Extreme snow crests
    float sparkle = step(0.965, hash21(floor(vUv * 12.0))) * ridgeCrest * extremeWeight;
    snowCol = mix(snowCol, vec3(1.0), sparkle * 0.45);

    // Stepped organic edge fade (echoes vanilla Snow.frag.glsl style without blurry halos)
    float edgeMask = smoothstep(0.02, 0.14, coverage + (h - 0.5) * 0.12);
    float deepAlpha = mix(0.28, 0.54, clamp(extraDepth * 2.0, 0.0, 1.0));
    float extremeAlpha = mix(0.66, 0.86, clamp((extraDepth - 0.5) * 2.0, 0.0, 1.0));
    float finalAlpha = mix(deepAlpha, extremeAlpha, extremeWeight) * edgeMask;

    // Slightly emphasize snowbank edges along cleared paths
    finalAlpha = clamp(finalAlpha + (bankShadow + bankHighlight) * 0.14 * edgeMask, 0.0, 0.90);

    outColor = vec4(clamp(snowCol, 0.0, 1.0), finalAlpha) * uMaterial._Color;
}
