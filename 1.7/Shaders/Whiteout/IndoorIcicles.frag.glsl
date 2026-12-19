#version 450
layout(location = 0) in vec4 vColor; // red: frost amount, green: distance down the wall quad
layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
} uMaterial;

float hash(float n)
{
    vec3 p = fract(n * vec3(.1031, .1030, .0973));
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}

// Keep the silhouette and facet coordinates of the nearest spike.
// The shoulder narrows faster than the stem, with a slight bend at the tip.
void spike(inout vec3 best, float x, float y, float len, float radius, float lean)
{
    float t = clamp(y / max(.001, len), 0.0, 1.0);
    float u = x - lean * t * (.4 + .6 * t);
    float w = radius * (1.0 - t) * (1.0 - .36 * smoothstep(.05, .43, t));
    float d = max(abs(u) - w, y - len);
    if (d < best.x) best = vec3(d, u / max(.008, w), t);
}

void main()
{
    float growth = clamp((vColor.r - .45) / .55, 0.0, 1.0);
    float aa = clamp(.55 * fwidth(vUv.x), .002, .042);
    float y = vColor.g * .75;
    if (growth <= .0 || y > .16 + growth * .57) discard;

    // Anchor clusters in world space, independent of the 1x1 wall grid.
    float row = floor(vUv.y + .75);
    float s = vUv.x * 1.03 + hash(row);
    float seed = floor(s) + row * 37.0;
    float a = hash(seed), b = hash(seed + 13.0), c = hash(seed + 27.0);
    float x = (fract(s) - .5) - .29 * (b - .5);
    float group = smoothstep(.0, .36, growth - .81 * a);
    float len = group * (.12 + .49 * growth) * (.40 + .60 * c);
    float r = (.062 + .057 * b) * group;
    float band = s * 6.0;
    float ridge = mix(hash(floor(band)), hash(floor(band) + 1.0), fract(band));
    float lip = (.027 + .077 * growth) * (.51 + .56 * ridge);
    float root = lip + r * .60 * (1.0 - smoothstep(.0, .32, abs(x)));
    vec3 shape = vec3(y - root, .0, .0);
    if (len > .01)
    {
        float offset = y - lip * .6;
        spike(shape, x, offset, len, r, (a - .5) * .088);
        float l = hash(seed * 1.32), h = hash(seed * 1.67);
        if (l > .34)
            spike(shape, x + .085 + .12 * a, offset, len * (.12 + .77 * l), r * .73, -.017);
        if (h > .33)
            spike(shape, x - .10 - .11 * c, offset, len * (.08 + .73 * h), r * .61, .012);
        if (b > .41)
            spike(shape, x + .275, offset, len * (.16 + .36 * a), r * .52, -.008);
    }

    float d = shape.x;
    if (d > .016 + aa) discard;
    float ink = 1.0 - smoothstep(.012 - aa, .012 + aa, d);
    float body = 1.0 - smoothstep(-aa, aa, d);
    // A dark blue edge, a shaded right facet and an interrupted glint on the left.
    float u = shape.y, t = shape.z;
    vec3 col = mix(vec3(.34,.69,.90), vec3(.13,.40,.66), smoothstep(.02,.19,u + t * .3));
    float shine = (1.0 - smoothstep(.08,.30,abs(u + .42 - t * .19)))
                * (1.0 - smoothstep(.50,.74,t)) * smoothstep(.02,.10,t);
    col = mix(col, vec3(.89,.98,1.0), .88 * shine);
    // A broken snow crust joins each shoulder to the wall.
    float chips = abs(fract(band * 1.8 + ridge) - .5);
    float crust = y / root + .30 * chips + .19 * ridge;
    float cap = 1.0 - smoothstep(.80, .92 + aa * 4.0, crust);
    col = mix(col, vec3(.54,.80,.99), cap);
    float glint = (1.0 - smoothstep(.05,.16,abs(crust - .72)))
                * smoothstep(.36,.60,ridge) * (1.0 - smoothstep(.008,.028,aa));
    col = mix(col, vec3(.90,.98,1.0), .76 * glint);
    col = mix(vec3(.045,.10,.16), col, body);
    outColor = vec4(col, ink * .96 * smoothstep(.0,.25,growth)) * uMaterial._Color;
}
