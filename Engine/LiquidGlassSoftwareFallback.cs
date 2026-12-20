using System;
using System.Threading.Tasks;
using SkiaSharp;

namespace ClassIsland.LiquidGlassPlugin.Engine;

internal static class LiquidGlassSoftwareFallback
{
	public unsafe static void RenderBackdropGlass(SKCanvas canvas, SKBitmap? backdrop, float width, float height, float radius, float dpi, float strength, float transparency, float edgeStart, float sideBoost, bool isDark, SKPoint snapTL, SKPoint snapAxisX, SKPoint snapAxisY, SKPoint mouse)
	{
		int w = Math.Max(1, (int)MathF.Ceiling(width));
		int num = Math.Max(1, (int)MathF.Ceiling(height));
		bool hasTex = backdrop != null && backdrop.Width > 0 && backdrop.Height > 0;
		int texW = (hasTex ? backdrop.Width : 0);
		int texH = (hasTex ? backdrop.Height : 0);
		int texStride = (hasTex ? backdrop.RowBytes : 0);
		byte* texBase = (byte*)(hasTex ? ((IntPtr)backdrop.GetPixels()).ToPointer() : null);
		if (texBase == null)
		{
			hasTex = false;
		}
		SKBitmap val = new SKBitmap(w, num, (SKColorType)6, (SKAlphaType)2);
		try
		{
			byte* dstBase = (byte*)((IntPtr)val.GetPixels()).ToPointer();
			int dstStride = val.RowBytes;
			float hw = width * 0.5f;
			float hh = height * 0.5f;
			float minDim = MathF.Min(width, height);
			float rd = Math.Clamp(radius, 1f, MathF.Min(hw, hh));
			float dpr = MathF.Max(1f, dpi);
			float bzMax = MathF.Max(1f, minDim * 0.48f);
			float bzMin = MathF.Min(11f, bzMax);
			float bz = Math.Clamp(MathF.Max(rd * 1.15f, minDim * 0.42f), bzMin, bzMax);
			float sBoost = Math.Clamp(sideBoost, 0.5f, 2f);
			float t = Math.Clamp(edgeStart, 0f, 1f);
			float maxInwardCap = Lerp(minDim * 0.82f, bz * 0.62f, t);
			float satBoost = Lerp(1.18f, 1.52f, transparency);
			float brightLift = Lerp(1.01f, 1.05f, transparency);
			Parallel.For(0, num, (int y) =>
			{
				byte* ptr = dstBase + y * dstStride;
				float num2 = (float)y + 0.5f;
				float num3 = num2 - hh;
				for (int i = 0; i < w; i++)
				{
					float num4 = (float)i + 0.5f;
					float num5 = num4 - hw;
					float num6 = Sdb(num5, num3, hw, hh, rd);
					float num7 = Clamp01(0.5f - num6 * dpr);
					if (num7 <= 0.001f)
					{
						ptr[i * 4] = 0;
						ptr[i * 4 + 1] = 0;
						ptr[i * 4 + 2] = 0;
						ptr[i * 4 + 3] = 0;
					}
					else
					{
						float num8 = MathF.Abs(num5) - hw + rd;
						float num9 = MathF.Abs(num3) - hh + rd;
						float x;
						float num13;
						if (num8 > 0f || num9 > 0f)
						{
							float num10 = MathF.Max(num8, 0f);
							float num11 = MathF.Max(num9, 0f);
							float num12 = MathF.Sqrt(num10 * num10 + num11 * num11) + 1E-05f;
							x = (float)MathF.Sign(num5) * (num10 / num12);
							num13 = (float)MathF.Sign(num3) * (num11 / num12);
						}
						else if (num8 > num9)
						{
							x = MathF.Sign(num5);
							num13 = 0f;
						}
						else
						{
							x = 0f;
							num13 = MathF.Sign(num3);
						}
						float num14 = MathF.Min(MathF.Max(rd, bz), MathF.Min(hw, hh));
						float num15 = MathF.Abs(num5) - hw + num14;
						float num16 = MathF.Abs(num3) - hh + num14;
						float num20;
						float num21;
						if (num15 > 0f || num16 > 0f)
						{
							float num17 = MathF.Max(num15, 0f);
							float num18 = MathF.Max(num16, 0f);
							float num19 = MathF.Sqrt(num17 * num17 + num18 * num18) + 1E-05f;
							num20 = (float)MathF.Sign(num5) * (num17 / num19);
							num21 = (float)MathF.Sign(num3) * (num18 / num19);
						}
						else if (num15 > num16)
						{
							num20 = MathF.Sign(num5);
							num21 = 0f;
						}
						else
						{
							num20 = 0f;
							num21 = MathF.Sign(num3);
						}
						float num22 = Clamp01((0f - num6) / bz);
						float num23 = 1f - num22;
						float num24 = 1f - MathF.Sqrt(MathF.Max(0f, 1f - num23 * num23));
						float num25 = num24 * strength * 0.48f;
						float num26 = maxInwardCap * (num25 / (num25 + maxInwardCap * 0.62f + 0.001f));
						float t2 = num20 * num20;
						float num27 = Lerp(1f, sBoost, t2);
						float num28 = (0f - num20) * num26 * num27;
						float num29 = (0f - num21) * num26;
						float num30 = 0.042f * Math.Clamp(strength / 72f, 0f, 1.8f) * (0.55f + 0.85f * num24) * Lerp(1f, 0.75f + 0.3f * sBoost, t2);
						float item4;
						float item5;
						float item6;
						if (hasTex)
						{
							float item = SampleBgra(texBase, texW, texH, texStride, snapTL, snapAxisX, snapAxisY, num4 + num28 * (1f + num30), num2 + num29 * (1f + num30)).r;
							float item2 = SampleBgra(texBase, texW, texH, texStride, snapTL, snapAxisX, snapAxisY, num4 + num28, num2 + num29).g;
							float item3 = SampleBgra(texBase, texW, texH, texStride, snapTL, snapAxisX, snapAxisY, num4 + num28 * (1f - num30), num2 + num29 * (1f - num30)).b;
							(float r, float g, float b) tuple = Saturate(item, item2, item3, satBoost);
							item4 = tuple.r;
							item5 = tuple.g;
							item6 = tuple.b;
							item4 = MathF.Min(item4 * brightLift, 1f);
							item5 = MathF.Min(item5 * brightLift, 1f);
							item6 = MathF.Min(item6 * brightLift, 1f);
						}
						else
						{
							item4 = (isDark ? 0.11f : 0.9f);
							item5 = (isDark ? 0.14f : 0.93f);
							item6 = (isDark ? 0.24f : 0.98f);
						}
						float t3 = Smoothstep(-0.05f, 0.05f, MathF.Abs(num13) - MathF.Abs(x));
						float num31 = Lerp(0.32f, (num13 < 0f) ? 0.8f : 0.12f, t3);
						float num32 = Clamp01((num6 + 1.15f) * dpr + 0.5f);
						float num33 = num4 - mouse.X;
						float num34 = num2 - mouse.Y;
						float num35 = 0.16f * MathF.Pow(1f - Clamp01(MathF.Sqrt(num33 * num33 + num34 * num34) / MathF.Max(105f, minDim * 1.05f)), 1.8f);
						float num36 = Clamp01(1f - (1f - num35) * (1f - num31 * num32));
						float num37 = (isDark ? 0.8f : 0.55f);
						item4 = Lerp(item4, 1f, num36 * num37);
						item5 = Lerp(item5, 1f, num36 * num37);
						item6 = Lerp(item6, 1f, num36 * num37);
						if (!isDark)
						{
							item4 = Lerp(item4, 0.28f, num32 * 0.22f);
							item5 = Lerp(item5, 0.36f, num32 * 0.22f);
							item6 = Lerp(item6, 0.54f, num32 * 0.22f);
						}
						ptr[i * 4] = (byte)Math.Clamp((int)(item6 * num7 * 255f + 0.5f), 0, 255);
						ptr[i * 4 + 1] = (byte)Math.Clamp((int)(item5 * num7 * 255f + 0.5f), 0, 255);
						ptr[i * 4 + 2] = (byte)Math.Clamp((int)(item4 * num7 * 255f + 0.5f), 0, 255);
						ptr[i * 4 + 3] = (byte)Math.Clamp((int)(num7 * 255f + 0.5f), 0, 255);
					}
				}
			});
			canvas.DrawBitmap(val, new SKRect(0f, 0f, width, height), (SKPaint)null);
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private unsafe static (float r, float g, float b) SampleBgra(byte* basePtr, int w, int h, int stride, SKPoint tl, SKPoint ax, SKPoint ay, float cx, float cy)
	{
		float maxX = MathF.Max(0.5f, (float)w - 1.001f);
		float maxY = MathF.Max(0.5f, (float)h - 1.001f);
		float num = Math.Clamp(tl.X + cx * ax.X + cy * ay.X, 0f, maxX);
		float num2 = Math.Clamp(tl.Y + cx * ax.Y + cy * ay.Y, 0f, maxY);
		int num3 = (int)num;
		int num4 = (int)num2;
		int num5 = Math.Min(num3 + 1, w - 1);
		int num6 = Math.Min(num4 + 1, h - 1);
		float t = num - (float)num3;
		float t2 = num2 - (float)num4;
		byte* ptr = basePtr + num4 * stride;
		byte* ptr2 = basePtr + num6 * stride;
		int num7 = num3 * 4;
		int num8 = num5 * 4;
		float a = Lerp((int)ptr[num7], (int)ptr[num8], t);
		float a2 = Lerp((int)ptr[num7 + 1], (int)ptr[num8 + 1], t);
		float a3 = Lerp((int)ptr[num7 + 2], (int)ptr[num8 + 2], t);
		float b = Lerp((int)ptr2[num7], (int)ptr2[num8], t);
		float b2 = Lerp((int)ptr2[num7 + 1], (int)ptr2[num8 + 1], t);
		float b3 = Lerp((int)ptr2[num7 + 2], (int)ptr2[num8 + 2], t);
		return (r: Lerp(a3, b3, t2) / 255f, g: Lerp(a2, b2, t2) / 255f, b: Lerp(a, b, t2) / 255f);
	}

	private static float Sdb(float px, float py, float bx, float by, float r)
	{
		float x = MathF.Abs(px) - bx + r;
		float num = MathF.Abs(py) - by + r;
		float num2 = MathF.Max(x, 0f);
		float num3 = MathF.Max(num, 0f);
		return MathF.Min(MathF.Max(x, num), 0f) + MathF.Sqrt(num2 * num2 + num3 * num3) - r;
	}

	private static (float r, float g, float b) Saturate(float r, float g, float b, float s)
	{
		float a = r * 0.213f + g * 0.715f + b * 0.072f;
		return (r: Clamp01(Lerp(a, r, s)), g: Clamp01(Lerp(a, g, s)), b: Clamp01(Lerp(a, b, s)));
	}

	private static float Clamp01(float v)
	{
		if (!(v < 0f))
		{
			if (!(v > 1f))
			{
				return v;
			}
			return 1f;
		}
		return 0f;
	}

	private static float Lerp(float a, float b, float t)
	{
		return a + (b - a) * t;
	}

	private static float Smoothstep(float e0, float e1, float x)
	{
		float num = Clamp01((x - e0) / (e1 - e0));
		return num * num * (3f - 2f * num);
	}
}
