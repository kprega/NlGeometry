using NlGeometry.Core.Ir;
using NlGeometry.Core.Layouts;
using NlGeometry.Core.MathTypes;
using Xunit;

namespace NlGeometry.Core.Tests.Layouts;

public class LayoutExpanderTests
{
    private static readonly Aabb UnitBox = new(new Vec3(-0.5, -0.5, 0.0), new Vec3(0.5, 0.5, 1.0));
    private static readonly TextSpan Span0 = new(1, 1, 1, 1);

    private static LayoutParams MakeParams(
        double? spacing = null,
        double? spacingX = null,
        double? spacingY = null,
        int? rows = null,
        int? cols = null,
        double? radius = null,
        double? startAngleDeg = null,
        bool orientRadial = false,
        double? scale = null,
        Direction? direction = null) =>
        new(
            Spacing: spacing,
            SpacingX: spacingX,
            SpacingY: spacingY,
            Rows: rows,
            Cols: cols,
            Radius: radius,
            StartAngleDeg: startAngleDeg,
            OrientRadial: orientRadial,
            Scale: scale,
            Direction: direction);

    [Fact]
    public void Linear_ThreeUnitBoxes_Spacing2_ReCentersRun()
    {
        var layout = new LayoutDef(
            Id: "row",
            Kind: LayoutKind.Linear,
            MemberId: "cube",
            Count: 3,
            Params: MakeParams(spacing: 2.0),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.True(result.IsSuccess);
        var placements = result.Value;
        Assert.Equal(3, placements.Count);

        // step = extent(1) + spacing(2) = 3; centered around index (n-1)/2 = 1
        // offsets: (0-1)*3=-3, (1-1)*3=0, (2-1)*3=3
        Assert.Equal(-3.0, placements[0].Offset.X, precision: 9);
        Assert.Equal(0.0, placements[0].Offset.Y, precision: 9);
        Assert.Equal(0.0, placements[0].Offset.Z, precision: 9);
        Assert.Equal(0.0, placements[1].Offset.X, precision: 9);
        Assert.Equal(3.0, placements[2].Offset.X, precision: 9);

        // face-to-face gap between member 0 and member 1 equals the spacing (2),
        // not the center-to-center step (3): far face of box0 = -3+0.5=-2.5,
        // near face of box1 = 0-0.5=-0.5, gap = -0.5 - (-2.5) = 2.0
        double box0FarFaceX = placements[0].Offset.X + 0.5;
        double box1NearFaceX = placements[1].Offset.X - 0.5;
        Assert.Equal(2.0, box1NearFaceX - box0FarFaceX, precision: 9);

        foreach (var p in placements)
        {
            Assert.Equal(0.0, p.YawRadians, precision: 9);
            Assert.Equal(1.0, p.ScaleFactor, precision: 9);
        }
    }

    [Fact]
    public void Grid_TwoByThree_Spacing1_ReCenters()
    {
        var layout = new LayoutDef(
            Id: "plate",
            Kind: LayoutKind.Grid,
            MemberId: "cube",
            Count: 6,
            Params: MakeParams(rows: 2, cols: 3, spacingX: 1.0, spacingY: 1.0),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.True(result.IsSuccess);
        var placements = result.Value;
        Assert.Equal(6, placements.Count);

        // stepX = 1(extent)+1(spacingX)=2, stepY = 1+1=2
        // centerCol=(3-1)/2=1, centerRow=(2-1)/2=0.5
        // row-major order: i = r*3+c
        var expected = new (double X, double Y)[]
        {
            (-2.0, -1.0), // r0 c0
            (0.0, -1.0),  // r0 c1
            (2.0, -1.0),  // r0 c2
            (-2.0, 1.0),  // r1 c0
            (0.0, 1.0),   // r1 c1
            (2.0, 1.0),   // r1 c2
        };

        for (int i = 0; i < 6; i++)
        {
            Assert.Equal(expected[i].X, placements[i].Offset.X, precision: 9);
            Assert.Equal(expected[i].Y, placements[i].Offset.Y, precision: 9);
            Assert.Equal(0.0, placements[i].Offset.Z, precision: 9);
        }

        // face-to-face gap along X between (r0,c0) and (r0,c1): far face of c0
        // = -2+0.5=-1.5, near face of c1 = 0-0.5=-0.5, gap = 1.0 = spacingX
        double c0FarFaceX = placements[0].Offset.X + 0.5;
        double c1NearFaceX = placements[1].Offset.X - 0.5;
        Assert.Equal(1.0, c1NearFaceX - c0FarFaceX, precision: 9);

        // face-to-face gap along Y between (r0,c0) and (r1,c0): far face of r0
        // = -1+0.5=-0.5, near face of r1 = 1-0.5=0.5, gap = 1.0 = spacingY
        double r0FarFaceY = placements[0].Offset.Y + 0.5;
        double r1NearFaceY = placements[3].Offset.Y - 0.5;
        Assert.Equal(1.0, r1NearFaceY - r0FarFaceY, precision: 9);
    }

    [Fact]
    public void Grid_RowsTimesColsNotEqualCount_ReturnsNLG203()
    {
        var layout = new LayoutDef(
            Id: "bad_grid",
            Kind: LayoutKind.Grid,
            MemberId: "cube",
            Count: 6,
            Params: MakeParams(rows: 2, cols: 2),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Diagnostics, d => d.Code == "NLG203");
    }

    [Fact]
    public void Radial_SixMembers_RadiusTen_NoOrient_PlacesOnCircleWithoutYaw()
    {
        var layout = new LayoutDef(
            Id: "ring",
            Kind: LayoutKind.Radial,
            MemberId: "s",
            Count: 6,
            Params: MakeParams(radius: 10.0),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.True(result.IsSuccess);
        var placements = result.Value;
        Assert.Equal(6, placements.Count);

        double sqrt3over2 = Math.Sqrt(3) / 2.0;
        // theta_i = 0 + 2*pi*i/6 = i * 60 degrees
        var expected = new (double X, double Y)[]
        {
            (10.0, 0.0),                 // i=0,   0 deg
            (5.0, 10.0 * sqrt3over2),    // i=1,  60 deg
            (-5.0, 10.0 * sqrt3over2),   // i=2, 120 deg
            (-10.0, 0.0),                // i=3, 180 deg
            (-5.0, -10.0 * sqrt3over2),  // i=4, 240 deg
            (5.0, -10.0 * sqrt3over2),   // i=5, 300 deg
        };

        for (int i = 0; i < 6; i++)
        {
            Assert.Equal(expected[i].X, placements[i].Offset.X, precision: 9);
            Assert.Equal(expected[i].Y, placements[i].Offset.Y, precision: 9);
            Assert.Equal(0.0, placements[i].Offset.Z, precision: 9);
            Assert.Equal(0.0, placements[i].YawRadians, precision: 9);
        }
    }

    [Fact]
    public void Radial_SixMembers_RadiusTen_WithOrient_YawsEachMemberToItsAngle()
    {
        var layout = new LayoutDef(
            Id: "ring",
            Kind: LayoutKind.Radial,
            MemberId: "s",
            Count: 6,
            Params: MakeParams(radius: 10.0, orientRadial: true),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.True(result.IsSuccess);
        var placements = result.Value;

        // theta_i = i * (2*pi/6) = i * pi/3
        for (int i = 0; i < 6; i++)
        {
            double expectedTheta = i * (Math.PI / 3.0);
            Assert.Equal(expectedTheta, placements[i].YawRadians, precision: 9);
        }
    }

    [Fact]
    public void Radial_StartAngleDeg45_FirstMemberIsAtExactlyFortyFiveDegrees()
    {
        var layout = new LayoutDef(
            Id: "signs",
            Kind: LayoutKind.Radial,
            MemberId: "b",
            Count: 4,
            Params: MakeParams(radius: 5.0, startAngleDeg: 45.0),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.True(result.IsSuccess);
        var placements = result.Value;
        Assert.Equal(4, placements.Count);

        double theta0 = 45.0 * Math.PI / 180.0;
        Assert.Equal(5.0 * Math.Cos(theta0), placements[0].Offset.X, precision: 9);
        Assert.Equal(5.0 * Math.Sin(theta0), placements[0].Offset.Y, precision: 9);
        Assert.Equal(0.0, placements[0].Offset.Z, precision: 9);
    }

    [Fact]
    public void Radial_MissingRadius_ReturnsNLG202()
    {
        var layout = new LayoutDef(
            Id: "ring",
            Kind: LayoutKind.Radial,
            MemberId: "s",
            Count: 6,
            Params: MakeParams(),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Diagnostics, d => d.Code == "NLG202");
    }

    [Fact]
    public void Stacked_FiveLevels_Scale0_8_Spacing0_ProducesExactCumulativeZ()
    {
        var layout = new LayoutDef(
            Id: "tower",
            Kind: LayoutKind.Stacked,
            MemberId: "cube",
            Count: 5,
            Params: MakeParams(spacing: 0.0, scale: 0.8),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.True(result.IsSuccess);
        var placements = result.Value;
        Assert.Equal(5, placements.Count);

        // heights: h_i = 1 * 0.8^i -> h0=1, h1=0.8, h2=0.64, h3=0.512, h4=0.4096
        // Offset.Z = member bottom (local boxes have Min.Z = 0), cumulative with spacing=0:
        //   b0 = 0
        //   b1 = h0             = 1
        //   b2 = h0+h1          = 1.8
        //   b3 = h0+h1+h2       = 2.44
        //   b4 = h0+h1+h2+h3    = 2.952
        Assert.Equal(0.0, placements[0].Offset.Z, precision: 9);
        Assert.Equal(1.0, placements[1].Offset.Z, precision: 9);
        Assert.Equal(1.8, placements[2].Offset.Z, precision: 9);
        Assert.Equal(2.44, placements[3].Offset.Z, precision: 9);
        Assert.Equal(2.952, placements[4].Offset.Z, precision: 9);

        Assert.Equal(1.0, placements[0].ScaleFactor, precision: 9);
        Assert.Equal(0.8, placements[1].ScaleFactor, precision: 9);
        Assert.Equal(0.64, placements[2].ScaleFactor, precision: 9);
        Assert.Equal(0.512, placements[3].ScaleFactor, precision: 9);
        Assert.Equal(0.4096, placements[4].ScaleFactor, precision: 9);

        foreach (var p in placements)
        {
            Assert.Equal(0.0, p.Offset.X, precision: 9);
            Assert.Equal(0.0, p.Offset.Y, precision: 9);
            Assert.Equal(0.0, p.YawRadians, precision: 9);
        }
    }

    [Fact]
    public void Stacked_ThreeUnitBoxes_Spacing0_5_FaceToFaceGapMatchesSpacing()
    {
        var layout = new LayoutDef(
            Id: "tower",
            Kind: LayoutKind.Stacked,
            MemberId: "cube",
            Count: 3,
            Params: MakeParams(spacing: 0.5),
            Span: Span0);

        var result = LayoutExpander.Expand(layout, UnitBox);

        Assert.True(result.IsSuccess);
        var placements = result.Value;

        // no scale: height stays 1 at every level. Offset.Z = bottom_i = i*(1+0.5) = i*1.5
        Assert.Equal(0.0, placements[0].Offset.Z, precision: 9);
        Assert.Equal(1.5, placements[1].Offset.Z, precision: 9);
        Assert.Equal(3.0, placements[2].Offset.Z, precision: 9);

        // face-to-face gap: top of box0 = 0 + height 1 = 1.0, bottom of box1 = 1.5
        // gap = 1.5 - 1.0 = 0.5, matching the requested spacing exactly
        double box0TopZ = placements[0].Offset.Z + 1.0;
        double box1BottomZ = placements[1].Offset.Z;
        Assert.Equal(0.5, box1BottomZ - box0TopZ, precision: 9);

        foreach (var p in placements)
        {
            Assert.Equal(1.0, p.ScaleFactor, precision: 9);
        }
    }
}
