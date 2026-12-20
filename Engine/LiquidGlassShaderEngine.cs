using System;
using SkiaSharp;

namespace ClassIsland.LiquidGlassPlugin.Engine;

public static class LiquidGlassShaderEngine
{
    private static readonly Lazy<SKRuntimeEffect?> GeminiEffectLazy = new Lazy<SKRuntimeEffect?>(CompileGeminiEffect);
    private static readonly Lazy<SKRuntimeEffect?> GlassBackdropEffectLazy = new Lazy<SKRuntimeEffect?>(CompileGlassBackdropEffect);
    private static readonly Lazy<SKRuntimeEffect?> GlassProceduralEffectLazy = new Lazy<SKRuntimeEffect?>(CompileGlassProceduralEffect);

    private const string GeminiBgHelper = """
float lg_hash(float2 p) {
    return fract(sin(dot(p, float2(127.1, 311.7))) * 43758.5453123);
}

float lg_smoothstep(float e0, float e1, float x) {
    float t = clamp((x - e0) / (e1 - e0), 0.0, 1.0);
    return t * t * (3.0 - 2.0 * t);
}

float3 lg_geminiBg(float2 uv, float t, float isDark) {
    float w1 = sin(t * 0.37 + uv.x * 2.4) * 0.08 + cos(t * 0.23 - uv.x * 1.5) * 0.05;
    float w2 = cos(t * 0.31 - uv.x * 2.9 + 1.4) * 0.09 + sin(t * 0.19 + uv.x * 1.9) * 0.04;
    float breathe = 0.5 + 0.5 * sin(t * 0.42);

    float2 c1 = float2(0.56 + sin(t * 0.21) * 0.16, 1.04 + cos(t * 0.29) * 0.04);
    float2 d1 = (uv - c1) * float2(1.15, 1.65);
    float g1 = exp(-dot(d1, d1) * (2.25 - 0.22 * breathe));

    float2 c2 = float2(0.24 + cos(t * 0.18 + 0.8) * 0.18, 1.02 + sin(t * 0.25) * 0.05);
    float2 d2 = (uv - c2) * float2(1.05, 1.75);
    float g2 = exp(-dot(d2, d2) * 2.55);

    float2 c3 = float2(0.76 + sin(t * 0.27 + 2.1) * 0.14, 0.94 + w1 * 0.55);
    float2 d3 = (uv - c3) * float2(1.25, 2.25);
    float g3 = exp(-dot(d3, d3) * 3.1);

    float bottomRamp = lg_smoothstep(0.42 + w1 * 0.35, 1.06, uv.y);
    float ribbonWave = 0.5 + 0.5 * sin(uv.x * 4.2 + t * 0.45 + w2 * 3.0);

    float3 col;
    if (isDark > 0.5) {
        float3 topBlack = float3(0.002, 0.004, 0.010);
        float3 midNavy  = float3(0.024, 0.044, 0.135);
        float3 cobalt   = float3(0.095, 0.175, 0.500);
        float3 indigo   = float3(0.145, 0.135, 0.440);
        float3 cerulean = float3(0.110, 0.285, 0.640);

        col = mix(topBlack, midNavy, bottomRamp * 0.95);
        col += cobalt * g1 * (0.92 + 0.18 * breathe);
        col += indigo * g2 * 0.68;
        col += cerulean * g3 * (0.42 + 0.16 * ribbonWave);
        float topHint = exp(-pow(uv.y * 2.8, 2.0)) * 0.032;
        col += float3(0.07, 0.13, 0.34) * topHint;
    } else {
        float3 topPearl = float3(0.965, 0.974, 0.992);
        float3 midMist  = float3(0.890, 0.928, 0.992);
        float3 skyBlue  = float3(0.680, 0.805, 1.000);
        float3 lavender = float3(0.765, 0.755, 0.995);
        float3 cyanGlow = float3(0.660, 0.885, 0.995);

        col = mix(topPearl, midMist, bottomRamp * 0.85);
        col = mix(col, skyBlue, clamp(g1 * 0.62, 0.0, 0.72));
        col = mix(col, lavender, clamp(g2 * 0.45, 0.0, 0.55));
        col = mix(col, cyanGlow, clamp(g3 * (0.28 + 0.12 * ribbonWave), 0.0, 0.40));
    }

    float dither = (lg_hash(uv * 1024.0 + fract(t) * 17.0) - 0.5) / 255.0;
    return clamp(col + dither, 0.0, 1.0);
}
""";

    private const string GeminiEffectSksl = GeminiBgHelper + """

uniform float2 uResolution;
uniform float uTime;
uniform float uIsDark;

half4 main(float2 fragCoord) {
    float2 uv = fragCoord / max(uResolution, float2(1.0));
    float3 col = lg_geminiBg(uv, uTime, uIsDark);
    return half4(half3(col), 1.0);
}
""";

    private const string LiquidGlassCoreHelper = """
float lg_sstep(float e0, float e1, float x) {
    float t = clamp((x - e0) / (e1 - e0), 0.0, 1.0);
    return t * t * (3.0 - 2.0 * t);
}

float lg_sdb(float2 p, float2 b, float r) {
    float2 q = abs(p) - b + r;
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

float lg_ph(float z) {
    return 1.0 / (1.0 + exp(-1.702 * clamp(z, -12.0, 12.0)));
}

float3 lg_sat(float3 c, float s) {
    float l = dot(c, float3(0.213, 0.715, 0.072));
    return clamp(mix(float3(l), c, s), 0.0, 1.0);
}

float lg_ins(float2 q, float2 h, float rd, float2 o, float sp, float sg, float al) {
    return al * lg_ph(lg_sdb(q - o, h - 1.0 - sp, max(rd - 1.0 - sp, 0.0)) / max(sg, 0.001));
}
""";

    public const string GlassBackdropSksl = LiquidGlassCoreHelper + """

uniform shader uBackdrop;
uniform float2 uSize;
uniform float2 uSnapTL;
uniform float2 uSnapAxisX;
uniform float2 uSnapAxisY;
uniform float2 uSnapMaxPx;
uniform float uRadius;
uniform float uDpi;
uniform float uStrength;
uniform float uTransparency;
uniform float uEdgeStart;
uniform float uSideBoost;
uniform float uTime;
uniform float2 uMouse;
uniform float uHover;
uniform float uPress;
uniform float2 uRipplePos;
uniform float uRippleRadius;
uniform float uRippleAlpha;
uniform float uIsDark;
uniform float4 uTint;

half4 main(float2 fragCoord) {
    float2 c = fragCoord;
    float2 h = uSize * 0.5;
    float2 q = c - h;
    float minDim = min(uSize.x, uSize.y);
    float rd = clamp(uRadius, 1.0, min(h.x, h.y));
    float sd = lg_sdb(q, h, rd);

    float dpi = max(uDpi, 1.0);
    float cov = clamp(0.5 - sd * dpi, 0.0, 1.0);
    if (cov <= 0.001) {
        return half4(0.0);
    }

    float2 a = abs(q) - h + rd;
    float2 n = (a.x > 0.0 || a.y > 0.0)
        ? sign(q) * normalize(max(a, 0.0) + 1e-5)
        : (a.x > a.y ? float2(sign(q.x), 0.0) : float2(0.0, sign(q.y)));

    float bzMax = max(1.0, minDim * 0.48);
    float bzMin = min(11.0, bzMax);
    float bz = clamp(max(rd * 1.15, minDim * 0.42), bzMin, bzMax);

    float rdOpt = min(max(rd, bz), min(h.x, h.y));
    float2 aOpt = abs(q) - h + rdOpt;
    float2 nOpt = (aOpt.x > 0.0 || aOpt.y > 0.0)
        ? sign(q) * normalize(max(aOpt, 0.0) + 1e-5)
        : (aOpt.x > aOpt.y ? float2(sign(q.x), 0.0) : float2(0.0, sign(q.y)));

    float u = clamp(-sd / bz, 0.0, 1.0);
    float invU = 1.0 - u;
    float mg = 1.0 - sqrt(max(0.0, 1.0 - invU * invU));

    float2 dirN = q / max(length(q), 0.001);
    float dirPhase = dirN.x * 2.4 + dirN.y * 1.9;
    float fluidWave = (sin(dirPhase * 2.2 + uTime * 1.35) * 0.05 + cos(q.x * 0.022 - q.y * 0.026 + uTime * 0.95) * 0.035) * invU;

    float2 rippleDisp = float2(0.0);
    float rippleSpec = 0.0;
    if (uRippleAlpha > 0.002) {
        float2 rp = c - uRipplePos;
        float rDist = length(rp) + 0.001;
        float ring = exp(-pow((rDist - uRippleRadius) / 22.0, 2.0)) * uRippleAlpha;
        rippleDisp = (rp / rDist) * ring * (8.0 + uStrength * 0.12);
        rippleSpec = ring * 0.28;
    }

    float edgeSens = clamp(uEdgeStart, 0.0, 1.0);
    float sideBoost = clamp(uSideBoost, 0.5, 2.0);
    float maxInwardCap = mix(minDim * 0.82, bz * 0.62, edgeSens);
    float rawMag = mg * uStrength * 0.48;
    float dispMag = maxInwardCap * (rawMag / (rawMag + maxInwardCap * 0.62 + 0.001));

    float nx2 = nOpt.x * nOpt.x;
    float sideGain = mix(1.0, sideBoost, nx2);
    float2 offset = -nOpt * dispMag * (1.0 + fluidWave) * float2(sideGain, 1.0) + rippleDisp;

    float disp = 0.042 * clamp(uStrength / 72.0, 0.0, 1.8) * (0.55 + 0.85 * mg) * mix(1.0, 0.75 + 0.30 * sideBoost, nx2);
    float rawFrost = 1.0 - clamp(uTransparency, 0.0, 1.0);
    float frost = pow(rawFrost, 1.65);

    float2 cG = c + offset;
    float2 pG = clamp(uSnapTL + cG.x * uSnapAxisX + cG.y * uSnapAxisY, float2(0.5), uSnapMaxPx);

    float3 col;
    if (disp > 0.002) {
        float2 cR = c + offset * (1.0 + disp);
        float2 cB = c + offset * (1.0 - disp);
        float2 pR = clamp(uSnapTL + cR.x * uSnapAxisX + cR.y * uSnapAxisY, float2(0.5), uSnapMaxPx);
        float2 pB = clamp(uSnapTL + cB.x * uSnapAxisX + cB.y * uSnapAxisY, float2(0.5), uSnapMaxPx);
        col = float3(
            sample(uBackdrop, pR).r,
            sample(uBackdrop, pG).g,
            sample(uBackdrop, pB).b
        );
    } else {
        col = sample(uBackdrop, pG).rgb;
    }

    // 4-tap rotated box blur (4 fetches instead of 12, skipped when ultra-clear)
    if (frost > 0.006) {
        float blurR = frost * frost * 9.5 + frost * 1.1;
        float2 b1 = blurR * uSnapAxisX + (blurR * 0.5) * uSnapAxisY;
        float2 b2 = (-blurR * 0.5) * uSnapAxisX + blurR * uSnapAxisY;
        float3 blurCol = 0.25 * (
            sample(uBackdrop, clamp(pG + b1, float2(0.5), uSnapMaxPx)).rgb +
            sample(uBackdrop, clamp(pG - b1, float2(0.5), uSnapMaxPx)).rgb +
            sample(uBackdrop, clamp(pG + b2, float2(0.5), uSnapMaxPx)).rgb +
            sample(uBackdrop, clamp(pG - b2, float2(0.5), uSnapMaxPx)).rgb
        );
        col = mix(col, blurCol, clamp(frost * 0.95, 0.0, 0.92));
    }

    float satBoost = mix(1.18, 1.52, uTransparency);
    float brightLift = mix(1.01, 1.05, uTransparency);
    col = clamp(lg_sat(col, satBoost) * brightLift, 0.0, 1.0);

    float3 baseTint = uIsDark > 0.5 ? float3(0.06, 0.10, 0.22) : float3(0.97, 0.99, 1.0);
    float baseAlpha = mix(0.36, 0.00, clamp(uTransparency * 1.08, 0.0, 1.0));
    col = mix(col, baseTint, baseAlpha);
    if (uTint.a > 0.001) {
        col = mix(col, uTint.rgb, uTint.a * mix(0.75, 0.22, uTransparency));
    }

    float bevelMask = pow(1.0 - u, 1.50);
    float rimScale = clamp(minDim / 96.0, 0.28, 1.0);
    float mouseBoost = 0.03 + 0.17 * uHover + 0.14 * uPress;
    float mouseRadius = max(105.0, minDim * 1.05);
    float mouseGlow = mouseBoost * pow(1.0 - clamp(length(c - uMouse) / mouseRadius, 0.0, 1.0), 1.8);
    float topGlow = (0.06 + 0.02 * uTransparency) * (1.0 - clamp(length((c - float2(h.x, 0.0)) / (max(uSize, float2(1.0)) * float2(1.10, 0.28))) / 0.48, 0.0, 1.0));

    float A = 1.0 - (1.0 - mouseGlow) * (1.0 - topGlow);

    float tEdge = lg_sstep(-0.05, 0.05, abs(n.y) - abs(n.x));
    float shimmer = 0.12 * pow(0.5 + 0.5 * sin(dirPhase * 1.6 - uTime * 1.1), 3.0);
    float sideBorderWeight = mix(0.28, 0.44, clamp((sideBoost - 0.5) / 2.0, 0.0, 1.0));
    float borderWeight = mix(sideBorderWeight, n.y < 0.0 ? 0.80 : 0.12, tEdge) + shimmer + 0.16 * uHover;
    float borderMask = clamp((sd + 1.15) * dpi + 0.5, 0.0, 1.0);
    A = 1.0 - (1.0 - A) * (1.0 - clamp(borderWeight, 0.0, 0.95) * borderMask);

    float ip = clamp((-1.0 - sd) * dpi + 0.5, 0.0, 1.0);
    if (ip > 0.001) {
        float innerStrength = mix(0.42, 0.72, uTransparency);
        float sTop = 6.5 * rimScale;
        float sBot = 5.5 * rimScale;
        A = 1.0 - (1.0 - A)
            * (1.0 - ip * lg_ins(q, h, rd, float2(1.0, 1.0), 0.0, 0.5, 0.48 * innerStrength))
            * (1.0 - ip * lg_ins(q, h, rd, float2(-1.0, -1.0), 0.0, 0.5, 0.12 * innerStrength))
            * (1.0 - ip * bevelMask * lg_ins(q, h, rd, float2(0.0, sTop), -sTop * 0.75, max(sTop * 0.85, 1.5), 0.24 * innerStrength))
            * (1.0 - ip * bevelMask * lg_ins(q, h, rd, float2(0.0, -sBot), -sBot * 0.75, max(sBot * 0.85, 1.5), 0.14 * innerStrength));
    }

    A = clamp(A + rippleSpec * 1.15, 0.0, 0.94);

    float3 specColor = uIsDark > 0.5
        ? mix(float3(1.0), float3(0.84, 0.93, 1.0), 0.28 * (1.0 - u))
        : float3(1.0);

    float specScale = uIsDark > 0.5 ? 0.82 : 0.56;
    col = mix(col, specColor, A * specScale);

    if (uIsDark < 0.5) {
        col = mix(col, float3(0.28, 0.36, 0.54), borderMask * 0.22);
    }

    return half4(half3(col * cov), half(cov));
}
""";

    private const string GlassProceduralSksl = GeminiBgHelper + "\n" + LiquidGlassCoreHelper + """

uniform float2 uSize;
uniform float2 uWinOrigin;
uniform float2 uWinSize;
uniform float uRadius;
uniform float uDpi;
uniform float uStrength;
uniform float uTransparency;
uniform float uEdgeStart;
uniform float uSideBoost;
uniform float uTime;
uniform float2 uMouse;
uniform float uHover;
uniform float uPress;
uniform float2 uRipplePos;
uniform float uRippleRadius;
uniform float uRippleAlpha;
uniform float uIsDark;
uniform float4 uTint;

float3 sampleProc(float2 localDip) {
    float2 uv = (localDip + uWinOrigin) / max(uWinSize, float2(1.0));
    return lg_geminiBg(uv, uTime, uIsDark);
}

half4 main(float2 fragCoord) {
    float2 c = fragCoord;
    float2 h = uSize * 0.5;
    float2 q = c - h;
    float minDim = min(uSize.x, uSize.y);
    float rd = clamp(uRadius, 1.0, min(h.x, h.y));
    float sd = lg_sdb(q, h, rd);

    float dpi = max(uDpi, 1.0);
    float cov = clamp(0.5 - sd * dpi, 0.0, 1.0);
    if (cov <= 0.001) {
        return half4(0.0);
    }

    float2 a = abs(q) - h + rd;
    float2 n = (a.x > 0.0 || a.y > 0.0)
        ? sign(q) * normalize(max(a, 0.0) + 1e-5)
        : (a.x > a.y ? float2(sign(q.x), 0.0) : float2(0.0, sign(q.y)));

    float bzMax = max(1.0, minDim * 0.48);
    float bzMin = min(11.0, bzMax);
    float bz = clamp(max(rd * 1.15, minDim * 0.42), bzMin, bzMax);

    float rdOpt = min(max(rd, bz), min(h.x, h.y));
    float2 aOpt = abs(q) - h + rdOpt;
    float2 nOpt = (aOpt.x > 0.0 || aOpt.y > 0.0)
        ? sign(q) * normalize(max(aOpt, 0.0) + 1e-5)
        : (aOpt.x > aOpt.y ? float2(sign(q.x), 0.0) : float2(0.0, sign(q.y)));

    float u = clamp(-sd / bz, 0.0, 1.0);
    float invU = 1.0 - u;
    float mg = 1.0 - sqrt(max(0.0, 1.0 - invU * invU));

    float2 dirN = q / max(length(q), 0.001);
    float dirPhase = dirN.x * 2.4 + dirN.y * 1.9;
    float fluidWave = (sin(dirPhase * 2.2 + uTime * 1.35) * 0.05 + cos(q.x * 0.022 - q.y * 0.026 + uTime * 0.95) * 0.035) * invU;

    float2 rippleDisp = float2(0.0);
    float rippleSpec = 0.0;
    if (uRippleAlpha > 0.002) {
        float2 rp = c - uRipplePos;
        float rDist = length(rp) + 0.001;
        float ring = exp(-pow((rDist - uRippleRadius) / 22.0, 2.0)) * uRippleAlpha;
        rippleDisp = (rp / rDist) * ring * (8.0 + uStrength * 0.12);
        rippleSpec = ring * 0.28;
    }

    float edgeSens = clamp(uEdgeStart, 0.0, 1.0);
    float sideBoost = clamp(uSideBoost, 0.5, 2.0);
    float maxInwardCap = mix(minDim * 0.82, bz * 0.62, edgeSens);
    float rawMag = mg * uStrength * 0.48;
    float dispMag = maxInwardCap * (rawMag / (rawMag + maxInwardCap * 0.62 + 0.001));

    float nx2 = nOpt.x * nOpt.x;
    float sideGain = mix(1.0, sideBoost, nx2);
    float2 offset = -nOpt * dispMag * (1.0 + fluidWave) * float2(sideGain, 1.0) + rippleDisp;
    float disp = 0.038 * clamp(uStrength / 72.0, 0.0, 1.8) * (0.55 + 0.85 * mg) * mix(1.0, 0.75 + 0.30 * sideBoost, nx2);

    float3 col = float3(
        sampleProc(c + offset * (1.0 + disp)).r,
        sampleProc(c + offset).g,
        sampleProc(c + offset * (1.0 - disp)).b
    );

    col = clamp(lg_sat(col, mix(1.18, 1.52, uTransparency)) * mix(1.01, 1.05, uTransparency), 0.0, 1.0);
    float3 baseTint = uIsDark > 0.5 ? float3(0.06, 0.10, 0.22) : float3(0.97, 0.99, 1.0);
    col = mix(col, baseTint, mix(0.36, 0.00, clamp(uTransparency * 1.08, 0.0, 1.0)));
    if (uTint.a > 0.001) {
        col = mix(col, uTint.rgb, uTint.a * mix(0.75, 0.22, uTransparency));
    }

    float bevelMask = pow(1.0 - u, 1.50);
    float rimScale = clamp(minDim / 96.0, 0.28, 1.0);
    float mouseBoost = 0.03 + 0.17 * uHover + 0.14 * uPress;
    float mouseRadius = max(105.0, minDim * 1.05);
    float mouseGlow = mouseBoost * pow(1.0 - clamp(length(c - uMouse) / mouseRadius, 0.0, 1.0), 1.8);
    float topGlow = (0.06 + 0.02 * uTransparency) * (1.0 - clamp(length((c - float2(h.x, 0.0)) / (max(uSize, float2(1.0)) * float2(1.10, 0.28))) / 0.48, 0.0, 1.0));
    float A = 1.0 - (1.0 - mouseGlow) * (1.0 - topGlow);

    float tEdge = lg_sstep(-0.05, 0.05, abs(n.y) - abs(n.x));
    float shimmer = 0.12 * pow(0.5 + 0.5 * sin(dirPhase * 1.6 - uTime * 1.1), 3.0);
    float borderWeight = mix(0.28, n.y < 0.0 ? 0.80 : 0.12, tEdge) + shimmer + 0.16 * uHover;
    float borderMask = clamp((sd + 1.15) * dpi + 0.5, 0.0, 1.0);
    A = 1.0 - (1.0 - A) * (1.0 - clamp(borderWeight, 0.0, 0.95) * borderMask);

    float ip = clamp((-1.0 - sd) * dpi + 0.5, 0.0, 1.0);
    if (ip > 0.001) {
        float innerStrength = mix(0.42, 0.72, uTransparency);
        float sTop = 6.5 * rimScale;
        float sBot = 5.5 * rimScale;
        A = 1.0 - (1.0 - A)
            * (1.0 - ip * lg_ins(q, h, rd, float2(1.0, 1.0), 0.0, 0.5, 0.48 * innerStrength))
            * (1.0 - ip * lg_ins(q, h, rd, float2(-1.0, -1.0), 0.0, 0.5, 0.12 * innerStrength))
            * (1.0 - ip * bevelMask * lg_ins(q, h, rd, float2(0.0, sTop), -sTop * 0.75, max(sTop * 0.85, 1.5), 0.24 * innerStrength))
            * (1.0 - ip * bevelMask * lg_ins(q, h, rd, float2(0.0, -sBot), -sBot * 0.75, max(sBot * 0.85, 1.5), 0.14 * innerStrength));
    }

    A = clamp(A + rippleSpec * 1.15, 0.0, 0.94);
    float3 specColor = uIsDark > 0.5 ? mix(float3(1.0), float3(0.84, 0.93, 1.0), 0.28 * (1.0 - u)) : float3(1.0);
    col = mix(col, specColor, A * (uIsDark > 0.5 ? 0.82 : 0.56));
    if (uIsDark < 0.5) {
        col = mix(col, float3(0.28, 0.36, 0.54), borderMask * 0.22);
    }

    return half4(half3(col * cov), half(cov));
}
""";

    public static string? LastBackdropCompileError { get; private set; }
    public static string? LastGeminiCompileError { get; private set; }

    public static SKRuntimeEffect? GeminiEffect => GeminiEffectLazy.Value;
    public static SKRuntimeEffect? GlassBackdropEffect => GlassBackdropEffectLazy.Value;
    public static SKRuntimeEffect? GlassProceduralEffect => GlassProceduralEffectLazy.Value;

    private static SKRuntimeEffect? CompileGeminiEffect()
    {
        SKRuntimeEffect? result = SKRuntimeEffect.Create(GeminiEffectSksl, out string? error);
        LastGeminiCompileError = string.IsNullOrWhiteSpace(error) ? null : error;
        return result;
    }

    private static SKRuntimeEffect? CompileGlassBackdropEffect()
    {
        SKRuntimeEffect? result = SKRuntimeEffect.Create(GlassBackdropSksl, out string? error);
        LastBackdropCompileError = string.IsNullOrWhiteSpace(error) ? null : error;
        return result;
    }

    private static SKRuntimeEffect? CompileGlassProceduralEffect()
    {
        return SKRuntimeEffect.Create(GlassProceduralSksl, out _);
    }
}
