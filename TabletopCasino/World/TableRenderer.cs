using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using TabletopCasino.Core;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace TabletopCasino.World;

// Rotation is where the players' side points, in radians, the same way the game turns characters. No ball before the first spin.
// Legs: how much further than usual each leg reaches down, on uneven ground.
public readonly record struct PlacedTable(Vector3 Position, float Rotation, BallSpot? Ball = null, Vector4 Legs = default, float Opacity = 1, IReadOnlyList<ChipStack>? Chips = null, bool HighRoller = false, bool OnlyChips = false, bool Blackjack = false, IReadOnlyList<CardPose>? Cards = null);

public unsafe struct SceneInput
{
    public int Width, Height;
    public Matrix4x4 ViewProjection;
    // How far away the game's own picture is at each spot, 1 = close, 0 = far. Null = never hide the table.
    public ID3D11ShaderResourceView* Depth;
    // How much of the depth picture is in use, less than 1 with upscaling
    public Vector2 DepthScale;
    // Its transparency says where the game's menus are. Null = draw over them.
    public ID3D11ShaderResourceView* MenuMask;
    // The game's own picture, to light the table like the ground around it. Null = always daylight.
    public ID3D11ShaderResourceView* Screen;
}

// Draws tables to a see-through picture the size of the screen. No game code here, so tests can run it.
// Adapted from Tabletop Chess. How it hides behind things and menus was learned from Pictomancy (AGPL-3.0, github.com/sourpuh/ffxiv_pictomancy).
public sealed unsafe class TableRenderer : IDisposable
{
    private const uint Smoothing = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct Constants
    {
        public Matrix4x4 World;
        public Matrix4x4 ViewProjection;
        public Vector4 Tint;
        public Vector2 PixelToDepth;
        public float Tolerance;
        public uint Checks; // 1 = depth, 2 = menus, 4 = the half-round table
        public Vector3 Camera;
        public float ProbeWeight; // the size must be a multiple of 16
    }

    internal readonly record struct Part(uint Count, uint FirstIndex, int FirstVertex);
    internal sealed record Model(Part Table, Part Leg, Part Bowl, Part Rotor);

    // What takes long to make and needs no graphics card. Make it in the background, or the game stands still for a second.
    public sealed class Prepared
    {
        private static readonly (string Entry, string Target)[] Programs = [("TableVS", "vs_5_0"), ("ScreenVS", "vs_5_0"), ("TablePS", "ps_5_0"), ("ScreenPS", "ps_5_0"), ("ProbePS", "ps_5_0")];

        internal readonly Dictionary<string, byte[]> Code = Programs.ToDictionary(p => p.Entry, p => Compile(Sizes + Shaders, p.Entry, p.Target));
        internal readonly Picture ClassicPrint = TablePicture.Make(false), HighRollerPrint = TablePicture.Make(true), BlackjackPrint = TablePicture.MakeBlackjack();
        internal readonly List<Vertex> Vertices = [];
        internal readonly List<int> Indices = [];
        internal readonly Part Ball, Shadow;
        internal readonly Part[] Discs, Chips, Tens, Towers; // discs by player, chips by value: one, ten on each other, and a column to stretch
        internal readonly Model Classic, HighRoller;
        internal readonly Part[] BlackjackTables; // classic, high roller
        internal readonly Part[][] Cards; // the same, by card

        public Prepared()
        {
            Classic = AddModel(TableLook.Classic);
            HighRoller = AddModel(TableLook.HighRoller);
            bool[] looks = [false, true];
            BlackjackTables = looks.Select(rich => Add(TableShapes.BlackjackTable(rich ? TableLook.HighRoller : TableLook.Classic))).ToArray();
            Cards = looks.Select(rich => Enumerable.Range(0, Core.Cards.Count).Select(card => Add(TableShapes.Card(card, rich))).ToArray()).ToArray();
            Ball = Add(TableShapes.Ball());
            Shadow = Add(TableShapes.Shadow());
            Discs = TableShapes.PlayerColors.Select(color => Add(TableShapes.Disc(color))).ToArray();
            Chips = Pile.Values.Select((_, i) => Add(TableShapes.Chips(i, 1))).ToArray();
            Tens = Pile.Values.Select((_, i) => Add(TableShapes.Chips(i, 10))).ToArray();
            Towers = Pile.Values.Select((_, i) => Add(TableShapes.Tower(i))).ToArray();
        }

        private Model AddModel(TableLook look) => new(Add(TableShapes.Table(look)), Add(TableShapes.Leg(look)), Add(TableShapes.Bowl(look)), Add(TableShapes.Rotor(look)));

        private Part Add(Mesh mesh)
        {
            var part = new Part((uint)mesh.Indices.Count, (uint)Indices.Count, Vertices.Count);
            Vertices.AddRange(mesh.Vertices);
            Indices.AddRange(mesh.Indices);
            return part;
        }
    }

    // The sizes that the shader needs to know: the cloth, and the padded edge along and across
    private static readonly string Sizes = FormattableString.Invariant($"""
        #define CLOTH float2({RouletteLayout.HalfLength - RouletteLayout.Rim}, {RouletteLayout.HalfWidth - RouletteLayout.Rim})
        #define CORNER {TableShapes.Corner}
        #define WHEEL_X ({RouletteLayout.WheelX})
        #define EDGE float2(6.8, 0.17)
        #define HALF_ROUND float2({BlackjackLayout.Radius}, {BlackjackLayout.Straight})

        """);

    private const string Shaders = """
        cbuffer Constants : register(b0)
        {
            row_major float4x4 world;
            row_major float4x4 viewProjection;
            float4 tint;
            float2 pixelToDepth;
            float tolerance;
            uint checks;
            float3 camera;
            float probeWeight;
        };
        Texture2D<float> sceneDepth : register(t0);
        Texture2D<float4> drawn : register(t0);
        Texture2D<float4> menus : register(t1);
        Texture2D<float4> print : register(t2);
        Texture2D<float4> probe : register(t3);
        SamplerState smoothly : register(s0);

        struct Point
        {
            float4 position : SV_Position;
            float3 normal : NORMAL;
            float4 color : COLOR;
            float distance : DISTANCE;
            float3 spot : SPOT; // on the thing itself, so its texture moves along
            float3 seen : SEEN; // in the world
            nointerpolation float surface : SURFACE;
            float2 print : PRINT;
        };

        Point TableVS(float3 position : POSITION, float3 normal : NORMAL, float4 color : COLOR, float made : SURFACE, float2 printed : PRINT)
        {
            Point p;
            float4 there = mul(float4(position, 1), world);
            p.position = mul(there, viewProjection);
            p.normal = mul(float4(normal, 0), world).xyz;
            p.color = color * tint;
            p.distance = p.position.w;
            p.spot = position;
            p.seen = there.xyz;
            p.surface = made;
            p.print = printed;
            return p;
        }

        // How far behind the game's own picture something is. Depth is (constant / distance), so the ratio of the two says it.
        float Behind(float2 pixel, float depth, float distance)
        {
            float scene = sceneDepth.Load(int3(pixel * pixelToDepth, 0));
            return distance * (1 - depth / max(scene, 1e-9));
        }

        void HideBehindScene(float4 position, float distance)
        {
            if ((checks & 1) && Behind(position.xy, position.z, distance) > tolerance) discard;
        }

        float3 Linear(float3 color) { return pow(saturate(color), 2.2); }

        float Random(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1) * 17;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float Noise(float3 p)
        {
            float3 i = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(
                lerp(lerp(Random(i), Random(i + float3(1, 0, 0)), f.x), lerp(Random(i + float3(0, 1, 0)), Random(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Random(i + float3(0, 0, 1)), Random(i + float3(1, 0, 1)), f.x), lerp(Random(i + float3(0, 1, 1)), Random(i + 1), f.x), f.y), f.z);
        }

        float Clouds(float3 p) { return Noise(p) * 0.53 + Noise(p * 2.1 + 7) * 0.27 + Noise(p * 4.3 + 3) * 0.2; }

        // Details smaller than a pixel would flicker, so they fade to their middle. size: pixels' width in the detail's own measure
        float Calm(float detail, float middle, float size) { return lerp(detail, middle, saturate(size * 1.6 - 0.3)); }

        // Brightness of wood whose grain runs along y
        float Wood(float3 p)
        {
            float away = length(p.xz + float2(0.31, 0.17));
            float rings = away * 62 + Noise(p * float3(13, 2.6, 13)) * 4 + Noise(float3(away * 23, 0, 0)) * 5;
            float ring = frac(rings);
            // Some years are darker than others
            ring = smoothstep(0, 0.8, ring) * (1 - smoothstep(0.84, 1, ring)) * (0.3 + 0.7 * Random(floor(rings).xxx + 0.5));
            float3 fine = p * float3(420, 14, 420);
            float fiber = Calm(Noise(fine), 0.5, length(fwidth(fine)));
            float tone = Noise(p * float3(9, 1.5, 9) + 20);
            float3 streaks = p * float3(110, 5, 110);
            float streak = Calm(Noise(streaks), 0.5, length(fwidth(streaks)));
            return 1.17 - 0.2 * Calm(ring, 0.3, fwidth(rings)) - 0.13 * fiber - 0.17 * streak + 0.24 * (tone - 0.5);
        }

        // Tilts the surface along a height, in yalms, so that fine details catch the light
        float3 Bumped(float3 n, float3 at, float height)
        {
            float3 x = ddx_fine(at), y = ddy_fine(at), right = cross(y, n), up = cross(n, x);
            float size = dot(x, right);
            float3 slope = sign(size) * (ddx_fine(height) * right + ddy_fine(height) * up);
            return normalize(abs(size) * n - slope + n * 1e-12);
        }

        float2 Random2(float2 p) { return float2(Random(float3(p, 0.7)), Random(float3(p, 5.3))); }

        // Leather is covered in small pads. x: how close the gap to the next one is (0 = in the gap), y: which pad
        float2 Pads(float2 p)
        {
            float2 cell = floor(p), inside = p - cell;
            float first = 9, second = 9, which = 0;
            for (int i = 0; i < 9; i++)
            {
                float2 next = float2(i % 3 - 1, i / 3 - 1);
                float away = length(next + 0.15 + 0.7 * Random2(cell + next) - inside);
                if (away < first) { second = first; first = away; which = Random(float3(cell + next, 2.1)); }
                else second = min(second, away);
            }
            return float2(second - first, which);
        }

        // A faint pattern in the weave: the four suits by turns. 1 inside a sign
        float Suits(float2 p, float fine)
        {
            float2 cell = floor(p);
            float2 q = frac(p) - 0.5;
            int suit = (int)fmod(abs(cell.x + 2 * cell.y) + 0.5, 4);
            q.y = -q.y; // up is away from the players
            float side = abs(q.x), far;
            float stem = max(side - 0.02 - 0.12 * saturate(-q.y - 0.1), max(q.y, -q.y - 0.24));
            if (suit == 0) far = (side * 1.3 + abs(q.y) - 0.25) * 0.6; // diamond
            else if (suit == 1) // heart
                far = min(length(float2(side - 0.095, q.y - 0.07)) - 0.107, max((side * 1.05 - q.y - 0.21) * 0.69, q.y - 0.06));
            else if (suit == 2) // club
                far = min(min(length(q - float2(0, 0.13)) - 0.09, length(float2(side - 0.115, q.y + 0.03)) - 0.09), stem);
            else // spade: a heart upside down, on a stem
                far = min(min(length(float2(side - 0.09, q.y + 0.05)) - 0.1, max((side * 1.05 + q.y - 0.22) * 0.69, -0.04 - q.y)), stem);
            return saturate(0.5 - far / max(fine, 0.02));
        }

        // Rows of fans woven into the velvet, like the scales of a fish. 1 on their lines
        float Fans(float2 p, float fine)
        {
            p.y = -p.y; // they open away from the players
            float first = floor(p.y * 2) - 1;
            for (int i = 0; i < 3; i++)
            {
                float row = first + i;
                float2 middle = float2(floor(p.x + 0.5 * fmod(abs(row), 2)) + 0.5 - 0.5 * fmod(abs(row), 2), row * 0.5);
                float far = length(p - middle) * 2;
                if (far >= 1) continue;
                float ring = abs(frac(far * 4 + 0.5) - 0.5) / 4;
                return saturate(1 - ring / max(0.035, fine * 2));
            }
            return 0;
        }

        // What a polished surface mirrors: long lamps above the table
        float3 Lamps(float3 way)
        {
            float2 above = way.xz / max(way.y, 0.05);
            float2 lamp = smoothstep(0.36, 0.08, abs(float2(above.x - 0.35, abs(above.y + 0.2) - 0.55) * float2(0.32, 1.3)));
            return float3(1.0, 0.9, 0.72) * lamp.x * lamp.y * smoothstep(0.15, 0.4, way.y) * 1.5;
        }

        // What polished metal mirrors: a dark room with a bright band of light along the walls, tall windows and a warm ceiling
        float3 Room(float3 way)
        {
            float turn = atan2(way.x, way.z);
            float band = exp(-pow((way.y - 0.22) / 0.13, 2)), window = smoothstep(0.35, 0.9, sin(turn * 3 + 0.6)) * smoothstep(-0.25, 0.1, way.y);
            float3 room = lerp(float3(0.16, 0.10, 0.06), float3(0.62, 0.56, 0.48), smoothstep(-0.35, 0.75, way.y));
            return room + float3(1.0, 0.92, 0.78) * (0.55 * band + 0.7 * window * (1 - smoothstep(0.55, 0.95, way.y)));
        }

        // How dark the cloth gets towards the padded edge and the wheel
        float Nearby(float2 at)
        {
            if (checks & 4)
            {
                float near = min(HALF_ROUND.x - length(at - float2(0, HALF_ROUND.y)), at.y - HALF_ROUND.y);
                return lerp(0.5, 1, 1 - exp(-max(near, 0) / 0.035));
            }
            float2 q = abs(at) - CLOTH + CORNER;
            float edge = CORNER - length(max(q, 0)) - min(max(q.x, q.y), 0);
            float wheel = length(at - float2(WHEEL_X, 0)) - 0.4;
            return lerp(0.5, 1, 1 - exp(-max(edge, 0) / 0.035)) * lerp(0.55, 1, 1 - exp(-max(wheel, 0) / 0.05));
        }

        // The light where the table stands, from the color of the ground around it. 1 is a normal day.
        float3 LightHere(out float3 ground)
        {
            float4 seen = probe.Load(int3(0, 0, 0));
            ground = 0.16;
            if (seen.a < 0.01) return 1;
            ground = seen.rgb / seen.a;
            float bright = max(dot(ground, float3(0.21, 0.72, 0.07)), 0.002);
            // The ground may be dark or colored itself, so only follow it partly
            return clamp(sqrt(bright / 0.16), 0.32, 1.3) * lerp(1, clamp(ground / bright, 0.4, 1.8), 0.35);
        }

        float4 TablePS(Point p) : SV_Target
        {
            HideBehindScene(p.position, p.distance);
            int made = (int)(p.surface + 0.5);
            if (made == 0) return float4(p.color.rgb * p.color.a, p.color.a); // a shadow

            float3 n = normalize(p.normal), spot = p.spot;
            float3 color = Linear(p.color.rgb);
            // Its colors are already multiplied by its opacity
            float4 ink = print.Sample(smoothly, p.print);
            bool printed = made == 5 || made == 6 || made == 8 || made == 10 || made >= 12;
            if (printed) color = color * (1 - ink.a) + Linear(ink.rgb / max(ink.a, 0.001)) * ink.a;
            color = lerp(dot(color, float3(0.21, 0.72, 0.07)), color, 0.84); // the game's own colors are softer
            float gloss = 0.35, shine = 40, dark = 1;
            // Gold ink is real gold foil
            float foil = printed ? ink.a * smoothstep(0.28, 0.40, (ink.r - ink.b) / max(ink.a, 0.001)) * smoothstep(0.55, 0.68, ink.g / max(ink.a, 0.001)) : 0;
            float metal = made == 2 ? 1 : made == 10 ? 1 - ink.a : foil, height = 0, mirror = 0, velvet = 0;
            float pixel = length(fwidth(spot));
            if (made == 1 || made == 3 || made == 4)
            {
                float3 along = made == 1 ? spot : made == 3 ? spot.yxz + float3(0.2, 0, sign(spot.z) * 0.7) : spot.xzy + float3(sign(spot.x) * 0.7, 0, 0.3);
                color *= Wood(along);
                // Mahogany: bands that shimmer, and short dark pores
                float band = Noise(along * float3(34, 3, 34) + 3);
                color *= 0.8 + 0.5 * Calm(band * band, 0.33, pixel * 34);
                float3 pore = along * float3(900, 45, 900);
                color *= 1 - 0.45 * Calm(smoothstep(0.62, 0.8, Noise(pore)), 0.12, pixel * 900);
                gloss = 0.8; shine = 160; mirror = 0.10; // under a thick coat of lacquer, so nothing can be felt
            }
            else if (made == 2)
            {
                float3 fine = spot * 300;
                color *= 0.75 + 0.5 * Calm(Clouds(fine), 0.5, length(fwidth(fine)));
                gloss = 1; shine = 48; mirror = 0.8;
                height = 0.00006 * Calm(Noise(spot * float3(700, 700, 700)), 0.5, pixel * 700);
            }
            else if (made == 5) // felt: short threads, a little worn, and no shine
            {
                // Threads that go over and under each other
                const float threads = 620;
                float2 weave = spot.xz * threads;
                float over = fmod(abs(floor(weave.x) + floor(weave.y)), 2);
                float2 bend = abs(sin(weave * 3.14159));
                float thread = over > 0.5 ? bend.y * (0.6 + 0.4 * bend.x) : bend.x * (0.6 + 0.4 * bend.y);
                float size = pixel * threads;
                float uneven = Calm(Noise(float3(weave.x * 0.9, over * 9, weave.y * 0.08)), 0.5, size) + Calm(Noise(float3(weave.x * 0.08, 3 + over * 9, weave.y * 0.9)), 0.5, size);
                color *= (0.62 + 0.6 * Calm(thread, 0.6, size)) * (0.9 + 0.1 * uneven);
                color *= 0.93 + 0.14 * Clouds(spot * 5); // a little worn
                height = 0.0004 * Calm(thread, 0.6, size);
                float suit = Suits(spot.xz / 0.075, fwidth(spot.x / 0.075) + fwidth(spot.z / 0.075));
                color *= 1 + 0.16 * suit * (1 - ink.a);
                dark *= Nearby(spot.xz);
                gloss = 0.05; shine = 6;
            }
            else if (made == 7) // leather: small creases
            {
                float2 at = p.print * EDGE;
                float2 pads = Pads(at * 330 + 0.5 * Noise(float3(at * 90, 1)));
                float size = length(fwidth(at)) * 330;
                float pad = Calm(smoothstep(0, 0.35, pads.x), 0.75, size);
                color *= 0.62 * (0.55 + 0.5 * pad) * (0.9 + 0.2 * Calm(pads.y, 0.5, size));
                height = 0.00016 * pad * saturate(1.5 - 1.6 * size) + 0.0010 * Clouds(float3(at * float2(14, 30), 2));
                // The seam: a groove with light thread
                float seam = abs(p.print.y - 0.80) * EDGE.y, fine = max(length(fwidth(at)), 0.0002);
                float groove = smoothstep(0.0045, 0.001, seam);
                height -= 0.0022 * groove;
                dark *= 1 - 0.4 * groove;
                float along = abs(frac(at.x / 0.013) - 0.5) * 0.013;
                float stitch = saturate(0.5 - max(seam - 0.0013, along - 0.0046) / fine) * saturate(1.6 - fine / 0.004);
                color = lerp(color, float3(0.62, 0.42, 0.17), stitch);
                height += 0.0016 * stitch * sqrt(saturate(1 - pow(seam / 0.0016, 2)));
                gloss = lerp(0.2 + 0.25 * pad, 0.1, stitch); shine = 18; mirror = 0.03 * (1 - stitch);
            }
            else if (made == 8) // velvet: short hairs that lie this way and that, and shine at their tips
            {
                float lie = Clouds(spot * float3(7, 1, 15) + 4), hair = Calm(Noise(spot * float3(1500, 1, 1100)), 0.5, pixel * 1500);
                float fan = Fans(spot.xz / 0.115, pixel / 0.115) * (1 - saturate(pixel * 60 - 0.3));
                color *= (0.62 + 0.62 * lie) * (0.8 + 0.4 * hair);
                color *= 1 + 0.75 * fan * (1 - ink.a);
                height = 0.00025 * hair + 0.0035 * lie;
                velvet = (1 - 0.8 * ink.a) * (0.5 + lie);
                dark *= Nearby(spot.xz);
                gloss = 0.04; shine = 5;
            }
            else if (made == 9) // padded leather: soft diamonds, with a gold button where the folds cross
            {
                float2 at = p.print * EDGE, q = float2(p.print.x * 124, (at.y - 0.085) / 0.055);
                float2 fold = abs(frac(float2(q.x + q.y, q.x - q.y) + 0.5) - 0.5); // 0 in a fold
                float fine = max(length(fwidth(at)), 0.0002) / 0.055, soft = saturate(1.6 - fine * 6);
                float2 rise = saturate(fold * 2);
                rise *= 2 - rise;
                float puffy = rise.x * rise.y;
                float button0 = saturate(1 - length(fold) * 6);
                height = 0.0045 * puffy * soft * (1 - button0) + 0.00005 * Calm(Noise(float3(at * 700, 1)), 0.5, length(fwidth(at)) * 700);
                float crease = saturate(1 - min(fold.x, fold.y) / 0.09);
                dark *= 1 - 0.55 * crease * lerp(0.35, 1, soft);
                float button = saturate(0.5 + (0.0052 / 0.055 - length(fold) * 0.7071) / fine);
                color = lerp(color * (0.92 + 0.12 * puffy), Linear(float3(0.88, 0.67, 0.27)), button);
                dark = lerp(dark, 1, button);
                metal = button;
                gloss = lerp(0.45, 1, button); shine = 30; mirror = lerp(0.05, 0.5, button);
            }
            else if (made == 11) // black marble with gold veins
            {
                float3 at = spot * float3(11, 26, 11) + 2.6 * float3(Clouds(spot * 17), Clouds(spot * 17 + 5), Clouds(spot * 17 + 11));
                float thick = max(0.02, pixel * 22);
                float vein = saturate(1 - abs(Noise(at) - 0.5) / thick) * smoothstep(0.25, 0.7, Noise(spot * 19 + 2)) + 0.35 * saturate(1 - abs(Noise(at * 2.3 + 4) - 0.5) / (thick * 1.4));
                color = lerp(color * (0.5 + 1.3 * Clouds(spot * 16)), Linear(float3(0.90, 0.70, 0.34)), saturate(vein) * 0.85);
                gloss = 0.9; shine = 180; mirror = 0.14;
            }
            else if (made == 12) // a jewel: cut on the inside, so parts of it light up by turns
            {
                float3 view = normalize(camera - p.seen), aside = normalize(cross(n, float3(0.31, 0.2, 0.93)));
                float2 at = abs(p.normal.y) > 0.9 ? spot.xz : float2(spot.x + spot.z, spot.y);
                at = float2(at.x - at.y * 0.577, at.y * 1.155) / 0.0068;
                float2 cell = floor(at), inside = at - cell;
                float2 tilt = Random2(cell * 2 + (inside.x + inside.y > 1 ? 1 : 0)) - 0.5;
                float3 cut = normalize(n + 0.9 * (tilt.x * aside + tilt.y * cross(n, aside)));
                float seen = saturate(1.5 - pixel / 0.0068 * 2.5);
                float3 lit = 0.1 + 1.0 * Room(reflect(-view, cut)) + 2.2 * pow(saturate(dot(cut, normalize(view + float3(0.45, 0.8, -0.4)))), 40);
                color *= lerp(1, lerp(0.8, lit, seen), 1 - ink.a);
                gloss = 1; shine = 220; mirror = 0.16;
            }
            else if (made == 13) // mother-of-pearl: its colors change with where one stands
            {
                float phase = 1.7 * Clouds(spot * float3(70, 70, 130)) + 1.4 * abs(dot(n, normalize(camera - p.seen)));
                float3 sheen = 0.80 + 0.15 * cos(6.283 * (phase + float3(0, 0.33, 0.67)));
                color *= lerp(1, sheen, (1 - ink.a) * saturate(1.3 - pixel * 60));
                gloss = 1; shine = 200; mirror = 0.12;
            }
            else { gloss = 0.5; shine = 90; mirror = 0.06; }
            if (printed) { gloss = lerp(gloss, 1, metal); shine = lerp(shine, 48, metal); mirror = lerp(mirror, 0.5, metal); velvet = velvet * (1 - metal); }
            if (height != 0) n = Bumped(n, spot, height);

            float3 ground, here = LightHere(ground);
            float3 eye = normalize(camera - p.seen), towards = normalize(float3(0.45, 0.8, -0.4));
            if (dot(n, eye) < 0) n = -n;
            float sun = saturate(dot(n, towards) * 0.9 + 0.1);
            float3 sky = float3(0.50, 0.56, 0.64), below = 0.16 + 0.9 * ground;
            float3 light = lerp(below, sky, n.y * 0.5 + 0.5) + float3(1.0, 0.94, 0.84) * sun * 0.85;
            float edgeOn = pow(1 - saturate(dot(n, eye)), 4);
            float spark = pow(saturate(dot(n, normalize(towards + eye))), shine);
            float3 mirrored = lerp(below, sky, saturate(reflect(-eye, n).y * 0.8 + 0.4));
            float3 lamps = Lamps(reflect(-eye, n));
            float3 shiny = gloss * (spark * 0.35 + mirrored * (0.012 + 0.22 * edgeOn)) + lamps * mirror * (1 + 3 * edgeOn);
            // Gold: deep where the room is dark, nearly white where a lamp is
            float3 gold = color * (spark * 1.4 + Room(reflect(-eye, n)) * 1.25) + lerp(color, 1, 0.35) * lamps * 0.8;
            shiny = lerp(shiny, gold / (1 + 0.3 * dot(gold, 0.333)), metal);
            // Velvet is bright where one looks along it, and deep from above
            float along = 1 - saturate(dot(n, eye));
            color *= 1 + velvet * (2.6 * along * along - 0.15);
            color = (color * light * (1 - 0.55 * metal) * 0.86 + shiny) * dark * here;
            return float4(pow(saturate(color), 1 / 2.2) * p.color.a, p.color.a);
        }

        // One pixel: the color of the ground in a ring around the table, a little at a time so it changes softly
        float4 ProbePS(float4 position : SV_Position) : SV_Target
        {
            float2 size;
            menus.GetDimensions(size.x, size.y);
            float4 sum = 0;
            for (int i = 0; i < 48; i++)
            {
                float turn = i * 2.39996, away = 1.5 + 0.8 * (i / 48.0);
                float4 there = mul(mul(float4(cos(turn) * away, 0.01, sin(turn) * away, 1), world), viewProjection);
                float2 on = there.xy / there.w * float2(0.5, -0.5) + 0.5;
                if (there.w < 0.1 || any(on < 0) || any(on >= 1)) continue;
                // Skip what stands in front of the ground, and menus
                if ((checks & 1) && abs(Behind(on * size, there.z / there.w, there.w)) > 0.25) continue;
                float4 color = menus.Load(int3(on * size, 0));
                sum += float4(Linear(color.rgb), 1) * (checks & 2 ? 1 - color.a : 1);
            }
            return sum.a < 6 ? 0 : float4(sum.rgb / sum.a, 1) * probeWeight;
        }

        float4 ScreenVS(uint id : SV_VertexID) : SV_Position
        {
            float2 corner = float2((id << 1) & 2, id & 2);
            return float4(corner * float2(2, -2) + float2(-1, 1), 0, 1);
        }

        float4 ScreenPS(float4 position : SV_Position) : SV_Target
        {
            int3 pixel = int3(position.xy, 0);
            float4 color = drawn.Load(pixel);
            if (color.a <= 0) return 0;
            // ImGui multiplies by the transparency again, so undo it here
            color.rgb /= color.a;
            if (checks & 2) color.a *= 1 - menus.Load(pixel).a;
            return color;
        }
        """;

    private readonly ID3D11Device* device;
    private readonly ID3D11DeviceContext* immediate;
    private readonly ID3D11DeviceContext* context;
    private readonly List<nint> owned = [];
    private readonly List<nint> sized = [];

    private readonly ID3D11VertexShader* tableVs;
    private readonly ID3D11VertexShader* screenVs;
    private readonly ID3D11PixelShader* tablePs;
    private readonly ID3D11PixelShader* screenPs;
    private readonly ID3D11PixelShader* probePs;
    private readonly ID3D11RenderTargetView* probeTarget;
    private readonly ID3D11ShaderResourceView* probeView;
    private long probed;
    private readonly ID3D11SamplerState* smoothly;
    private readonly ID3D11ShaderResourceView* classicPrint;
    private readonly ID3D11ShaderResourceView* highRollerPrint;
    private readonly ID3D11ShaderResourceView* blackjackPrint;
    private readonly ID3D11InputLayout* layout;
    private readonly ID3D11Buffer* vertices;
    private readonly ID3D11Buffer* indices;
    private readonly ID3D11Buffer* constants;
    private readonly ID3D11BlendState* blend;
    private readonly ID3D11RasterizerState* raster;
    private readonly ID3D11DepthStencilState* solid;
    private readonly ID3D11DepthStencilState* seeThrough;

    // How many chips are drawn one by one: 7 yalms high on one spot, and less when many spots have towers. The rest is a plain column, which costs the same
    // however high it is. So towers have no limit, and nobody can freeze other people's games with them.
    private const int MostInDetail = 1000, MostOnTable = 10_000;
    private const float ChipSize = 1.2f; // a little larger than the bank's, to be seen from where the players stand
    private readonly Part ball, shadow;
    private readonly Part[] discs, chips, tens, towers;
    private readonly Model classic, highRoller;
    private readonly Part[] blackjackTables;
    private readonly Part[][] cards;

    private int width, height;
    private ID3D11Texture2D* smooth;
    private ID3D11Texture2D* flat;
    private ID3D11RenderTargetView* smoothTarget;
    private ID3D11DepthStencilView* depthTarget;
    private ID3D11ShaderResourceView* flatView;
    private ID3D11RenderTargetView* resultTarget;
    private ID3D11ShaderResourceView* resultView;

    public TableRenderer(ID3D11Device* device, Prepared prepared)
    {
        this.device = device;
        device->AddRef();
        owned.Add((nint)device);
        try
        {
            ID3D11DeviceContext* made;
            device->GetImmediateContext(&made);
            immediate = Own(made);
            // Everything is recorded here first, so the game's own drawing settings are left alone
            Check(device->CreateDeferredContext(0, &made));
            context = Own(made);

            fixed (byte* code = prepared.Code["TableVS"])
            fixed (ID3D11VertexShader** p = &tableVs) Check(device->CreateVertexShader(code, (nuint)prepared.Code["TableVS"].Length, null, p));
            Own(tableVs);
            fixed (byte* position = "POSITION\0"u8, normal = "NORMAL\0"u8, color = "COLOR\0"u8, surface = "SURFACE\0"u8, print = "PRINT\0"u8)
            fixed (byte* code = prepared.Code["TableVS"])
            fixed (ID3D11InputLayout** p = &layout)
            {
                var parts = stackalloc D3D11_INPUT_ELEMENT_DESC[]
                {
                    Input(position, DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT, 0),
                    Input(normal, DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT, 12),
                    Input(color, DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT, 24),
                    Input(surface, DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT, 40),
                    Input(print, DXGI_FORMAT.DXGI_FORMAT_R32G32_FLOAT, 44),
                };
                Check(device->CreateInputLayout(parts, 5, code, (nuint)prepared.Code["TableVS"].Length, p));
            }
            Own(layout);
            fixed (byte* code = prepared.Code["ScreenVS"])
            fixed (ID3D11VertexShader** p = &screenVs) Check(device->CreateVertexShader(code, (nuint)prepared.Code["ScreenVS"].Length, null, p));
            Own(screenVs);
            fixed (byte* code = prepared.Code["TablePS"])
            fixed (ID3D11PixelShader** p = &tablePs) Check(device->CreatePixelShader(code, (nuint)prepared.Code["TablePS"].Length, null, p));
            Own(tablePs);
            classicPrint = Print(prepared.ClassicPrint);
            highRollerPrint = Print(prepared.HighRollerPrint);
            blackjackPrint = Print(prepared.BlackjackPrint);
            var samplerDesc = new D3D11_SAMPLER_DESC
            {
                Filter = D3D11_FILTER.D3D11_FILTER_ANISOTROPIC,
                MaxAnisotropy = 8,
                AddressU = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
                AddressV = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
                AddressW = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
                ComparisonFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NEVER,
                MaxLOD = float.MaxValue,
            };
            fixed (ID3D11SamplerState** p = &smoothly) Check(device->CreateSamplerState(&samplerDesc, p));
            Own(smoothly);
            fixed (byte* code = prepared.Code["ScreenPS"])
            fixed (ID3D11PixelShader** p = &screenPs) Check(device->CreatePixelShader(code, (nuint)prepared.Code["ScreenPS"].Length, null, p));
            Own(screenPs);
            fixed (byte* code = prepared.Code["ProbePS"])
            fixed (ID3D11PixelShader** p = &probePs) Check(device->CreatePixelShader(code, (nuint)prepared.Code["ProbePS"].Length, null, p));
            Own(probePs);
            var probeDesc = new D3D11_TEXTURE2D_DESC(DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT, 1, 1, 1, 1, (uint)(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET));
            var nothing = stackalloc ushort[4];
            var empty = new D3D11_SUBRESOURCE_DATA { pSysMem = nothing, SysMemPitch = 8 };
            ID3D11Texture2D* probe;
            Check(device->CreateTexture2D(&probeDesc, &empty, &probe));
            Own(probe);
            fixed (ID3D11RenderTargetView** p = &probeTarget) Check(device->CreateRenderTargetView((ID3D11Resource*)probe, null, p));
            Own(probeTarget);
            fixed (ID3D11ShaderResourceView** p = &probeView) Check(device->CreateShaderResourceView((ID3D11Resource*)probe, null, p));
            Own(probeView);

            (classic, highRoller, ball, shadow, discs, chips, tens, towers) = (prepared.Classic, prepared.HighRoller, prepared.Ball, prepared.Shadow, prepared.Discs, prepared.Chips, prepared.Tens, prepared.Towers);
            (blackjackTables, cards) = (prepared.BlackjackTables, prepared.Cards);
            vertices = MakeBuffer<Vertex>(CollectionsMarshal.AsSpan(prepared.Vertices), D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER);
            indices = MakeBuffer<int>(CollectionsMarshal.AsSpan(prepared.Indices), D3D11_BIND_FLAG.D3D11_BIND_INDEX_BUFFER);
            constants = MakeBuffer<Constants>([default], D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER);

            var blendDesc = new D3D11_BLEND_DESC();
            blendDesc.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC
            {
                BlendEnable = true,
                SrcBlend = D3D11_BLEND.D3D11_BLEND_ONE,
                DestBlend = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA,
                BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
                SrcBlendAlpha = D3D11_BLEND.D3D11_BLEND_ONE,
                DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA,
                BlendOpAlpha = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
                RenderTargetWriteMask = (byte)D3D11_COLOR_WRITE_ENABLE.D3D11_COLOR_WRITE_ENABLE_ALL,
            };
            fixed (ID3D11BlendState** p = &blend) Check(device->CreateBlendState(&blendDesc, p));
            Own(blend);

            var rasterDesc = new D3D11_RASTERIZER_DESC
            {
                FillMode = D3D11_FILL_MODE.D3D11_FILL_SOLID,
                CullMode = D3D11_CULL_MODE.D3D11_CULL_NONE,
                DepthClipEnable = true,
                MultisampleEnable = true,
            };
            fixed (ID3D11RasterizerState** p = &raster) Check(device->CreateRasterizerState(&rasterDesc, p));
            Own(raster);

            var depthDesc = new D3D11_DEPTH_STENCIL_DESC
            {
                DepthEnable = true,
                DepthWriteMask = D3D11_DEPTH_WRITE_MASK.D3D11_DEPTH_WRITE_MASK_ALL,
                DepthFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_GREATER,
            };
            fixed (ID3D11DepthStencilState** p = &solid) Check(device->CreateDepthStencilState(&depthDesc, p));
            Own(solid);
            depthDesc.DepthWriteMask = D3D11_DEPTH_WRITE_MASK.D3D11_DEPTH_WRITE_MASK_ZERO;
            fixed (ID3D11DepthStencilState** p = &seeThrough) Check(device->CreateDepthStencilState(&depthDesc, p));
            Own(seeThrough);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // What is printed on one design's cloth and wheel, with smaller copies of itself, so it stays calm from far away
    private ID3D11ShaderResourceView* Print(Picture picture)
    {
        var desc = new D3D11_TEXTURE2D_DESC(DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, (uint)picture.Width, (uint)picture.Height, 1, 0,
            (uint)(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET),
            miscFlags: (uint)D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_GENERATE_MIPS);
        ID3D11Texture2D* texture;
        Check(device->CreateTexture2D(&desc, null, &texture));
        Own(texture);
        ID3D11ShaderResourceView* view;
        Check(device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view));
        Own(view);
        fixed (byte* pixels = picture.Rgba)
            immediate->UpdateSubresource((ID3D11Resource*)texture, 0, null, pixels, (uint)picture.Width * 4, 0);
        immediate->GenerateMips(view);
        return view;
    }

    // The picture stays valid until the next Draw or Dispose
    public ID3D11ShaderResourceView* Draw(in SceneInput scene, IReadOnlyList<PlacedTable> tables)
    {
        if (scene.Width != width || scene.Height != height)
            Resize(scene.Width, scene.Height);
        try
        {
            Record(scene, tables);
            ID3D11CommandList* list;
            Check(context->FinishCommandList(false, &list));
            immediate->ExecuteCommandList(list, true);
            list->Release();
        }
        finally
        {
            context->ClearState();
        }
        return resultView;
    }

    // A copy of what was drawn last, with smaller copies of itself. Stays until Dispose.
    public ID3D11ShaderResourceView* Keep()
    {
        var desc = new D3D11_TEXTURE2D_DESC(DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, (uint)width, (uint)height, 1, 0,
            (uint)(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET),
            miscFlags: (uint)D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_GENERATE_MIPS);
        ID3D11Texture2D* texture;
        Check(device->CreateTexture2D(&desc, null, &texture));
        Own(texture);
        ID3D11ShaderResourceView* view;
        Check(device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view));
        Own(view);
        ID3D11Resource* drawn;
        resultView->GetResource(&drawn);
        immediate->CopySubresourceRegion((ID3D11Resource*)texture, 0, 0, 0, 0, drawn, 0, null);
        drawn->Release();
        immediate->GenerateMips(view);
        return view;
    }

    private void Record(in SceneInput scene, IReadOnlyList<PlacedTable> tables)
    {
        var clear = stackalloc float[4];
        context->RSSetState(raster);
        context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        fixed (ID3D11Buffer** buffer = &constants)
        {
            context->VSSetConstantBuffers(0, 1, buffer);
            context->PSSetConstantBuffers(0, 1, buffer);
        }

        context->ClearRenderTargetView(smoothTarget, clear);
        context->ClearDepthStencilView(depthTarget, (uint)D3D11_CLEAR_FLAG.D3D11_CLEAR_DEPTH, 0, 0);
        context->OMSetBlendState(blend, null, uint.MaxValue);

        var depth = scene.Depth;
        context->PSSetShaderResources(0, 1, &depth);

        var values = new Constants
        {
            ViewProjection = scene.ViewProjection,
            PixelToDepth = Vector2.One,
            Checks = (depth != null ? 1u : 0) | (scene.MenuMask != null ? 2u : 0),
        };
        if (depth != null)
        {
            ID3D11Resource* resource;
            depth->GetResource(&resource);
            D3D11_TEXTURE2D_DESC desc;
            ((ID3D11Texture2D*)resource)->GetDesc(&desc);
            resource->Release();
            values.PixelToDepth = scene.DepthScale * new Vector2(desc.Width, desc.Height) / new Vector2(width, height);
        }

        // The camera is the one point that the lens can't place anywhere
        if (Matrix4x4.Invert(scene.ViewProjection, out var back))
            values.Camera = new Vector3(back.M31, back.M32, back.M33) / back.M34;

        void Set(Matrix4x4 world, Vector4 tint, float tolerance)
        {
            values.World = world;
            values.Tint = tint;
            values.Tolerance = tolerance;
            var copy = values;
            context->UpdateSubresource((ID3D11Resource*)constants, 0, null, &copy, 0, 0);
        }
        void DrawPart(Part part, Matrix4x4 world, Vector4 tint, float tolerance)
        {
            Set(world, tint, tolerance);
            context->DrawIndexed(part.Count, part.FirstIndex, part.FirstVertex);
        }

        void DrawBlackjack(PlacedTable placed, Vector4 tint)
        {
            fixed (ID3D11ShaderResourceView** print = &blackjackPrint) context->PSSetShaderResources(2, 1, print);
            var look = placed.HighRoller ? 1 : 0;
            values.Checks |= 4;
            DrawPart(blackjackTables[look], Place(placed, Vector3.Zero), tint, 0.02f);
            values.Checks &= ~4u;
            const float above = 0.0022f; // so that the back of a card isn't in the cloth
            // The higher a card is, the wider and fainter its shadow
            context->OMSetDepthStencilState(seeThrough, 0);
            foreach (var card in placed.Cards ?? [])
            {
                var size = 0.62f + 4 * card.At.Y;
                DrawPart(shadow, Matrix4x4.CreateScale(BlackjackLayout.CardWide * size, 1, BlackjackLayout.CardHigh * size) * Matrix4x4.CreateRotationY(card.Turn) * Place(placed, new Vector3(card.At.X, RouletteLayout.TopY + 0.0012f, card.At.Z)),
                    tint with { W = tint.W * 0.8f / (1 + 40 * card.At.Y) }, 0.02f);
            }
            context->OMSetDepthStencilState(solid, 0);
            foreach (var card in (placed.Cards ?? []).Append(new CardPose(Cards.Back, new Vector3(BlackjackLayout.Discards.X, TableShapes.DiscardsHigh, BlackjackLayout.Discards.Y), MathF.PI / 2, 1)))
                DrawPart(cards[look][Math.Max(0, card.Card)], Matrix4x4.CreateRotationZ(MathF.PI * card.Flip) * Matrix4x4.CreateRotationY(card.Turn)
                    * Place(placed, card.At + new Vector3(0, RouletteLayout.TopY + above, 0)), tint, 0.02f);
        }

        // shortcut: all tables get the light of the nearest one, give each its own pixel when that shows
        if (scene.Screen != null && tables.Count > 0)
        {
            var now = Environment.TickCount64;
            values.ProbeWeight = Math.Clamp(1 - MathF.Exp((probed - now) / 600f), 0.02f, 1);
            probed = now;
            var onePixel = new D3D11_VIEWPORT { Width = 1, Height = 1, MaxDepth = 1 };
            context->RSSetViewports(1, &onePixel);
            fixed (ID3D11RenderTargetView** target = &probeTarget) context->OMSetRenderTargets(1, target, null);
            var from = values.Camera;
            Set(Place(tables.MinBy(t => Vector3.DistanceSquared(t.Position, from)), Vector3.Zero), Vector4.One, 0);
            context->VSSetShader(screenVs, null, 0);
            context->PSSetShader(probePs, null, 0);
            var screen = scene.Screen;
            context->PSSetShaderResources(1, 1, &screen);
            context->Draw(3, 0);
        }

        var viewport = new D3D11_VIEWPORT { Width = width, Height = height, MaxDepth = 1 };
        context->RSSetViewports(1, &viewport);
        fixed (ID3D11RenderTargetView** target = &smoothTarget) context->OMSetRenderTargets(1, target, depthTarget);
        fixed (ID3D11ShaderResourceView** view = &probeView) context->PSSetShaderResources(3, 1, view);
        fixed (ID3D11SamplerState** sampler = &smoothly) context->PSSetSamplers(0, 1, sampler);
        context->IASetInputLayout(layout);
        uint stride = (uint)sizeof(Vertex), offset = 0;
        fixed (ID3D11Buffer** buffer = &vertices) context->IASetVertexBuffers(0, 1, buffer, &stride, &offset);
        context->IASetIndexBuffer(indices, DXGI_FORMAT.DXGI_FORMAT_R32_UINT, 0);
        context->VSSetShader(tableVs, null, 0);
        context->PSSetShader(tablePs, null, 0);

        // Ground shadows first, so every table covers them
        context->OMSetDepthStencilState(seeThrough, 0);
        foreach (var placed in tables.Where(t => !t.OnlyChips))
            DrawPart(shadow, Matrix4x4.CreateScale(placed.Blackjack ? 1.38f : 1.65f, 1, 0.95f) * Slope(placed.Legs, TableShapes.LegsOf(placed.Blackjack)) * Place(placed, new Vector3(0, 0.01f, 0)), new Vector4(1, 1, 1, placed.Opacity), 0.1f);

        var middle = new Vector3(RouletteLayout.WheelX, RouletteLayout.TopY, 0);
        foreach (var placed in tables)
        {
            var tint = new Vector4(1, 1, 1, placed.Opacity);
            var model = placed.HighRoller ? highRoller : classic;
            var print = placed.HighRoller ? highRollerPrint : classicPrint;
            context->PSSetShaderResources(2, 1, &print);
            context->OMSetDepthStencilState(solid, 0);
            if (placed.OnlyChips)
            {
                foreach (var stack in placed.Chips ?? [])
                    DrawPart(chips[stack.Top], Matrix4x4.CreateScale(ChipSize) * Place(placed, new Vector3(stack.X, RouletteLayout.TopY, stack.Z)), tint, 0.02f);
                continue;
            }
            var legs = TableShapes.LegsOf(placed.Blackjack);
            for (var i = 0; i < 4; i++)
                DrawPart(model.Leg, TableShapes.LongLeg(placed.Legs[i]) * Place(placed, legs[i]), tint, 0.02f);
            if (placed.Blackjack)
                DrawBlackjack(placed, tint);
            else
                DrawPart(model.Table, Place(placed, Vector3.Zero), tint, 0.02f);
            context->PSSetShaderResources(2, 1, &print);
            context->OMSetDepthStencilState(seeThrough, 0);
            if (!placed.Blackjack)
                DrawPart(shadow, Matrix4x4.CreateScale(0.47f, 1, 0.47f) * Place(placed, middle + new Vector3(0, 0.002f, 0)), tint, 0.02f);
            foreach (var stack in (placed.Chips ?? []).Where(s => s.Below == 0))
                DrawPart(shadow, Matrix4x4.CreateScale(0.034f, 1, 0.034f) * Place(placed, new Vector3(stack.X, RouletteLayout.TopY + 0.002f, stack.Z)), tint, 0.02f);
            context->OMSetDepthStencilState(solid, 0);
            if (!placed.Blackjack)
            {
                DrawPart(model.Bowl, Place(placed, middle), tint, 0.02f);
                DrawPart(model.Rotor, Matrix4x4.CreateRotationY(-(placed.Ball?.Rotor ?? 0)) * Place(placed, middle), tint, 0.02f);
            }
            var detailed = Math.Min(MostInDetail, MostOnTable / Math.Max(1, placed.Chips?.Count ?? 0));
            foreach (var stack in placed.Chips ?? [])
            {
                var bottom = RouletteLayout.TopY + 0.0025f + (stack.Below * TableShapes.ChipHeight + stack.Nth * TableShapes.DiscHeight) * ChipSize;
                DrawPart(discs[stack.Color % discs.Length], Matrix4x4.CreateScale(ChipSize) * Place(placed, new Vector3(stack.X, bottom, stack.Z)), tint, 0.02f);
                bottom += TableShapes.DiscHeight * ChipSize;
                // The largest at the bottom, tens at once
                var i = 0;
                for (var value = stack.Chips.Length - 1; value >= 0; value--)
                    for (int left = stack.Chips[value], some; left > 0; left -= some, i += some)
                    {
                        if (i >= detailed)
                        {
                            some = left;
                            DrawPart(towers[value], Matrix4x4.CreateScale(ChipSize, ChipSize * some, ChipSize) * Place(placed, new Vector3(stack.X, bottom + i * TableShapes.ChipHeight * ChipSize, stack.Z)), tint, 0.02f);
                            continue;
                        }
                        some = left >= 10 ? 10 : 1;
                        // Not quite straight, but the value can still be read
                        var (askewX, askewZ) = MathF.SinCos(i * 2.4f + stack.X * 90);
                        var at = new Vector3(stack.X + askewX * 0.0008f, bottom + i * TableShapes.ChipHeight * ChipSize, stack.Z + askewZ * 0.0008f);
                        DrawPart((some == 10 ? tens : chips)[value], Matrix4x4.CreateScale(ChipSize) * Matrix4x4.CreateRotationY(askewX * (value >= Pile.FirstPlaque ? 0.05f : 0.2f)) * Place(placed, at), tint, 0.02f);
                    }
                if (i > detailed + 9) // the column is open at the top
                    DrawPart(chips[stack.Top], Matrix4x4.CreateScale(ChipSize) * Place(placed, new Vector3(stack.X, bottom + (i - 1) * TableShapes.ChipHeight * ChipSize, stack.Z)), tint, 0.02f);
            }
            if (placed.Blackjack || placed.Ball is not { Visible: true } spot)
                continue;
            var (sin, cos) = MathF.SinCos(spot.Angle);
            DrawPart(ball, Place(placed, middle + new Vector3(cos * spot.Radius, spot.Height, sin * spot.Radius)), tint, 0.02f);
        }

        // Smooth the edges, then cut out the menus
        const DXGI_FORMAT format = DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM;
        context->ResolveSubresource((ID3D11Resource*)flat, 0, (ID3D11Resource*)smooth, 0, format);
        fixed (ID3D11RenderTargetView** target = &resultTarget) context->OMSetRenderTargets(1, target, null);
        context->OMSetBlendState(null, null, uint.MaxValue);
        context->OMSetDepthStencilState(null, 0);
        context->VSSetShader(screenVs, null, 0);
        context->PSSetShader(screenPs, null, 0);
        var views = stackalloc ID3D11ShaderResourceView*[] { flatView, scene.MenuMask };
        context->PSSetShaderResources(0, 2, views);
        context->Draw(3, 0);
    }

    // Lays something flat onto the ground that the legs stand on
    private static Matrix4x4 Slope(Vector4 legs, Vector3[] at)
    {
        var slope = Matrix4x4.Identity;
        var apart = 2 * new Vector3(at[1].X + at[3].X, 0, 2 * at[3].Z); // two pairs of legs, each twice this far from the middle
        slope.M12 = (legs.X + legs.Z - legs.Y - legs.W) / apart.X;
        slope.M32 = (legs.X + legs.Y - legs.Z - legs.W) / apart.Z;
        slope.M42 = -(legs.X + legs.Y + legs.Z + legs.W) / 4;
        return slope;
    }

    private static Matrix4x4 Place(PlacedTable table, Vector3 spot) =>
        Matrix4x4.CreateTranslation(spot) * Matrix4x4.CreateRotationY(table.Rotation) * Matrix4x4.CreateTranslation(table.Position);

    private void Resize(int newWidth, int newHeight)
    {
        (width, height) = (0, 0); // stays so if anything below fails, so the next Draw tries again
        Release(sized);

        const DXGI_FORMAT color = DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM;
        const uint target = (uint)D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET;
        const uint readable = (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE;
        ID3D11Texture2D* Texture(DXGI_FORMAT format, uint bind, uint samples)
        {
            var desc = new D3D11_TEXTURE2D_DESC(format, (uint)newWidth, (uint)newHeight, 1, 1, bind, sampleCount: samples);
            ID3D11Texture2D* made;
            Check(device->CreateTexture2D(&desc, null, &made));
            sized.Add((nint)made);
            return made;
        }

        smooth = Texture(color, target, Smoothing);
        flat = Texture(color, readable, 1);
        var depth = Texture(DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT, (uint)D3D11_BIND_FLAG.D3D11_BIND_DEPTH_STENCIL, Smoothing);
        var result = Texture(color, target | readable, 1);

        fixed (ID3D11RenderTargetView** p = &smoothTarget) Check(device->CreateRenderTargetView((ID3D11Resource*)smooth, null, p));
        sized.Add((nint)smoothTarget);
        fixed (ID3D11DepthStencilView** p = &depthTarget) Check(device->CreateDepthStencilView((ID3D11Resource*)depth, null, p));
        sized.Add((nint)depthTarget);
        fixed (ID3D11ShaderResourceView** p = &flatView) Check(device->CreateShaderResourceView((ID3D11Resource*)flat, null, p));
        sized.Add((nint)flatView);
        fixed (ID3D11RenderTargetView** p = &resultTarget) Check(device->CreateRenderTargetView((ID3D11Resource*)result, null, p));
        sized.Add((nint)resultTarget);
        fixed (ID3D11ShaderResourceView** p = &resultView) Check(device->CreateShaderResourceView((ID3D11Resource*)result, null, p));
        sized.Add((nint)resultView);
        (width, height) = (newWidth, newHeight);
    }

    private static byte[] Compile(string shaders, string entry, string target)
    {
        ID3DBlob* code;
        ID3DBlob* errors = null;
        var source = Encoding.UTF8.GetBytes(shaders);
        fixed (byte* text = source, name = Encoding.UTF8.GetBytes(entry + '\0'), version = Encoding.UTF8.GetBytes(target + '\0'))
        {
            var result = DirectX.D3DCompile(text, (nuint)source.Length, null, null, null, (sbyte*)name, (sbyte*)version, 0, 0, &code, &errors);
            var message = errors == null ? "" : Marshal.PtrToStringUTF8((nint)errors->GetBufferPointer());
            if (errors != null) errors->Release();
            if (result.FAILED) throw new InvalidOperationException($"{entry}: {message}");
        }
        var bytes = new Span<byte>(code->GetBufferPointer(), (int)code->GetBufferSize()).ToArray();
        code->Release();
        return bytes;
    }

    private static D3D11_INPUT_ELEMENT_DESC Input(byte* name, DXGI_FORMAT format, uint offset) => new()
    {
        SemanticName = (sbyte*)name,
        Format = format,
        AlignedByteOffset = offset,
        InputSlotClass = D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_VERTEX_DATA,
    };

    private ID3D11Buffer* MakeBuffer<T>(ReadOnlySpan<T> content, D3D11_BIND_FLAG bind) where T : unmanaged
    {
        var desc = new D3D11_BUFFER_DESC((uint)(content.Length * sizeof(T)), (uint)bind);
        ID3D11Buffer* made;
        fixed (T* p = content)
        {
            var data = new D3D11_SUBRESOURCE_DATA { pSysMem = p };
            Check(device->CreateBuffer(&desc, &data, &made));
        }
        return Own(made);
    }

    private T* Own<T>(T* thing) where T : unmanaged
    {
        owned.Add((nint)thing);
        return thing;
    }

    private static void Release(List<nint> things)
    {
        foreach (var thing in Enumerable.Reverse(things))
            if (thing != 0)
                ((IUnknown*)thing)->Release();
        things.Clear();
    }

    private static void Check(HRESULT result) => Marshal.ThrowExceptionForHR(result);

    public void Dispose()
    {
        Release(sized);
        Release(owned);
    }
}
