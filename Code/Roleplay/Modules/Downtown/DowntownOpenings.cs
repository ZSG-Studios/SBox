using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

internal enum DowntownOpeningKind { Door, Window }
internal enum DowntownHinge { None, Left, Right }
internal enum DowntownDoorStyle { Unspecified, Wood, Metal }

/// <summary>Closed world pose. Full local size is thickness (X), width (Y), height (Z).
/// Left pivots toward positive local Y at PivotOffset from the center. Windows have no hinge.</summary>
internal readonly record struct DowntownOpening( string Id, Vector3 Center, Rotation Rotation,
	Vector3 Size, DowntownHinge Hinge, DowntownOpeningKind Kind )
{
	internal DowntownDoorStyle Style { get; init; }
	// Default to the finished leaf edge unless a measured pivot is supplied.
	private readonly float? measuredPivot;
	internal float PivotOffset
	{
		get => measuredPivot ?? Size.y * 0.5f;
		init => measuredPivot = value;
	}
}

internal static class DowntownOpenings
{
	internal const string MapId = "thieves.rpdowntown3t";

	// MAIN door-passable and window-clear rows only. Gaps preserve original survey IDs.
	internal static IReadOnlyList<DowntownOpening> All { get; } =
		Array.AsReadOnly( new DowntownOpening[]
	{
		Door( "downtown.door001", -3012f, 1088f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door002", -3332f, 896f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door003", -3696f, 1356f, 198f, 90f, 48f, 108f ),
		Door( "downtown.door004", -3488f, 1716f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door005", -3392f, 1988f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door006", -3780f, 1888f, 214f, 0f, 48f, 108f ),
		Door( "downtown.door007", -3728f, 1988f, 214f, 90f, 48f, 108f ),
		Door( "downtown.door008", -3408f, 1796f, 214f, 90f, 48f, 108f ),
		Door( "downtown.door010", 1636f, -1491.9f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door011", 1004f, -2383.9f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door012", -2220f, 1384f, 477f, 0f, 52f, 106f ),
		Door( "downtown.door013", -2352f, 1340f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door014", -2176f, 1404f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door015", -2384f, 1340f, 198f, 90f, 48f, 108f ),
		Door( "downtown.door016", -2384f, 1340f, 334f, 90f, 48f, 108f ),
		Door( "downtown.door017", -2176f, 1060f, 334f, 90f, 48f, 108f ),
		Door( "downtown.door018", 1124f, 1408f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door019", 1440f, 1916f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door020", 1148f, 1792f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door021", 1508f, 1712f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door022", 1644f, 1864f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door023", 1492f, 1696f, 198f, 0f, 48f, 108f ),
		Door( "downtown.door024", 1492f, 1784f, 198f, 0f, 48f, 108f ),
		Door( "downtown.door028", -1508f, 3664f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door029", -1884f, 3776f, -82f, 0f, 48f, 108f ),
		Door( "downtown.door030", -1872f, -892f, -106f, 90f, 48f, 108f ),
		Door( "downtown.door031", -1728f, -892f, -106f, 90f, 48f, 108f ),
		Door( "downtown.door032", -2016f, -892f, -106f, 90f, 48f, 108f ),
		Door( "downtown.door033", -1572f, 104f, 86f, 0f, 48f, 108f ),
		Door( "downtown.door034", -1496f, 188f, 86f, 90f, 48f, 108f ),
		Door( "downtown.door035", -1496f, 20f, 86f, 90f, 48f, 108f ),
		Door( "downtown.door036", -1312f, -564f, 86f, 90f, 48f, 108f ),
		Door( "downtown.door037", -1564f, -824f, -106f, 0f, 48f, 108f ),
		Door( "downtown.door038", -1620f, -1248f, -106f, 0f, 48f, 108f ),
		Door( "downtown.door039", -1664f, -756f, -106f, 90f, 48f, 108f ),
		Door( "downtown.door040", -1872f, -756f, -106f, 90f, 48f, 108f ),
		Door( "downtown.door041", -944f, -1667.5f, 341f, 90f, 52f, 106f ),
		Door( "downtown.door042", -1360f, -1508f, 342f, 90f, 48f, 108f ),
		Door( "downtown.door043", -6336f, 6404f, 86f, 90f, 48f, 108f ),
		Door( "downtown.door044", -6628f, 6864f, 86f, 0f, 48f, 108f ),
		Door( "downtown.door045", -6844f, 6864f, 86f, 0f, 48f, 108f ),
		Door( "downtown.door046", -5988f, 6864f, 86f, 0f, 48f, 108f ),
		Door( "downtown.door047", -5988f, 6668f, 86f, 0f, 48f, 108f ),
		Door( "downtown.door048", -6080f, 6812f, 86f, 90f, 48f, 108f ),
		Door( "downtown.door049", -6080f, 6916f, 86f, 90f, 48f, 108f ),
		Door( "downtown.door050", -3936f, 5068f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door051", -3488f, 4604f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door052", -3356f, 4800f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door053", -3236f, 5136f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door054", -3236f, 4928f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door055", -5084f, 4960f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door056", -5084f, 4960f, 222f, 0f, 48f, 108f ),
		Door( "downtown.door057", -5084f, 4476f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door058", -5516f, 672f, 198f, 0f, 48f, 108f ),
		Door( "downtown.door059", -5668f, 604f, 198f, 90f, 48f, 108f ),
		Door( "downtown.door060", -5324f, 508f, 198f, 90f, 48f, 108f ),
		Door( "downtown.door061", -5516f, 400f, 62f, 0f, 48f, 108f ),
		Door( "downtown.door062", -5760f, 476f, 62f, 90f, 48f, 108f ),
		Door( "downtown.door065", 1892f, -224f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door066", 1884f, 324f, 278f, 90f, 48f, 108f ),
		Door( "downtown.door067", 1748f, 32f, 278f, 0f, 48f, 108f ),
		Door( "downtown.door068", 2040f, -412f, 278f, 90f, 48f, 108f ),
		Door( "downtown.door069", 1748f, 32f, 438f, 0f, 48f, 108f ),
		Door( "downtown.door070", 1956f, 176f, 438f, 0f, 48f, 108f ),
		Door( "downtown.door071", 1884f, 356f, 438f, 90f, 48f, 108f ),
		Door( "downtown.door072", -1080f, 180f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door073", -1120f, 28f, 214f, 90f, 48f, 108f ),
		Door( "downtown.door074", -808f, -508f, 358f, 90f, 48f, 108f ),
		Door( "downtown.door075", -1032f, -220f, 502f, 90f, 48f, 108f ),
		Door( "downtown.door081", -1080f, 12f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door082", -1120f, -508f, 214f, 90f, 48f, 108f ),
		Door( "downtown.door083", -996f, -248f, 358f, 0f, 48f, 108f ),
		Door( "downtown.door086", -3520f, 2564f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door087", -3904f, 2820f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door088", -3728f, 2948f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door089", -3676f, 3256f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door090", -3676f, 3256f, 198f, 0f, 48f, 108f ),
		Door( "downtown.door091", -3836f, 3256f, 198f, 0f, 48f, 108f ),
		Door( "downtown.door092", -3076f, 3264f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door093", -3204f, 3264f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door094", -3204f, 3008f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door095", -3408f, 2972f, 198f, 90f, 48f, 108f ),
		Door( "downtown.door096", -3272f, 3076f, 198f, 90f, 48f, 108f ),
		Door( "downtown.door100", -240f, 1764f, 294f, 90f, 48f, 108f ),
		Door( "downtown.door103", -240f, 1764f, 438f, 90f, 48f, 108f ),
		Door( "downtown.door106", -608f, 1388f, 438f, 90f, 48f, 108f ),
		Door( "downtown.door108", -240f, 1388f, 86f, 90f, 48f, 108f ),
		Door( "downtown.door109", -284f, 1076f, 86f, 0f, 48f, 108f ),
		Door( "downtown.door111", -240f, 1764f, 582f, 90f, 48f, 108f ),
		Door( "downtown.door112", -608f, 1388f, 582f, 90f, 48f, 108f ),
		Door( "downtown.door118", -240f, 1388f, 294f, 90f, 48f, 108f ),
		Door( "downtown.door119", -240f, 1388f, 438f, 90f, 48f, 108f ),
		Door( "downtown.door120", -240f, 1388f, 582f, 90f, 48f, 108f ),
		Door( "downtown.door121", -224f, 1412f, 934f, 90f, 48f, 108f ),
		Door( "downtown.door122", -660f, 1268f, 934f, 0f, 48f, 108f ),
		Door( "downtown.door124", 448f, 1116f, 262f, 90f, 48f, 108f ),
		Door( "downtown.door125", 448f, 1700f, 262f, 90f, 48f, 108f ),
		Door( "downtown.door126", 324f, 1116f, 262f, 90f, 48f, 108f ),
		Door( "downtown.door127", 324f, 1700f, 262f, 90f, 48f, 108f ),
		Door( "downtown.door128", 556f, 1028f, 262f, 0f, 48f, 108f ),
		Door( "downtown.door129", 556f, 1788f, 262f, 0f, 48f, 108f ),
		Door( "downtown.door130", 448f, 1116f, 406f, 90f, 48f, 108f ),
		Door( "downtown.door131", 448f, 1700f, 406f, 90f, 48f, 108f ),
		Door( "downtown.door132", 324f, 1116f, 406f, 90f, 48f, 108f ),
		Door( "downtown.door133", 324f, 1700f, 406f, 90f, 48f, 108f ),
		Door( "downtown.door134", 556f, 1028f, 406f, 0f, 48f, 108f ),
		Door( "downtown.door135", 556f, 1788f, 406f, 0f, 48f, 108f ),
		Door( "downtown.door136", 328f, 1228f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door137", 236f, 1648f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door138", 100f, 1648f, 54f, 0f, 48f, 108f ),
		Door( "downtown.door139", 172f, 1588f, 54f, 90f, 48f, 108f ),
		Door( "downtown.door140", 504f, 1588f, -90f, 90f, 48f, 108f ),
		Door( "downtown.door141", -1840f, 1660f, -203f, 90f, 52f, 106f ),
		Door( "downtown.door142", -1840f, 1220f, -203f, 90f, 52f, 106f ),
		Door( "downtown.door143", -1340f, 1408f, -203f, 0f, 52f, 106f ),
		Door( "downtown.door144", -3268f, 1216f, -203f, 0f, 52f, 106f ),
		Door( "downtown.door145", -1840f, 1892f, -203f, 90f, 52f, 106f ),
		Door( "downtown.door146", -1324f, 768f, -267f, 0f, 52f, 106f ),
		Door( "downtown.door147", -1156f, 768f, -219f, 0f, 52f, 106f ),
		Door( "downtown.door148", -3268f, 864f, -203f, 0f, 52f, 106f ),
		Door( "downtown.door149", -3364f, 784f, -347f, 0f, 52f, 106f ),
		Door( "downtown.door150", -3564f, 784f, -347f, 0f, 52f, 106f ),
		Door( "downtown.door151", -3464f, 684f, -347f, 90f, 52f, 106f ),
		Door( "downtown.door152", -2004f, 2484f, -235f, 0f, 52f, 106f ),
		Door( "downtown.door153", -3080f, 2340f, -203f, 90f, 52f, 106f ),
		Door( "downtown.door154", -2656f, 1468f, -203f, 90f, 52f, 106f ),
		Door( "downtown.door156", -952f, 2108f, -283f, 90f, 52f, 106f ),

		Window( "downtown.window007", -3288f, 1323.5f, 208f, 90f, 48f, 80f ),
		Window( "downtown.window008", -3192f, 1323.5f, 208f, 90f, 48f, 80f ),
		Window( "downtown.window009", -3096f, 1323.5f, 208f, 90f, 48f, 80f ),
		Window( "downtown.window010", -3336f, 1832f, 66f, 0f, 160f, 44f ),
		Window( "downtown.window011", -3780f, 2566.5f, 72f, 90f, 40f, 80f ),
		Window( "downtown.window012", -3724f, 2566.5f, 72f, 90f, 40f, 80f ),
		Window( "downtown.window013", -3668f, 2566.5f, 72f, 90f, 40f, 80f ),
		Window( "downtown.window014", -3612f, 2566.5f, 72f, 90f, 40f, 80f ),
		Window( "downtown.window015", -1277.5f, -1672f, 80f, 0f, 24f, 88f ),
		Window( "downtown.window016", -1277.5f, -1512f, 80f, 0f, 24f, 88f ),
		Window( "downtown.window017", -1010f, -1672f, 80f, 0f, 24f, 88f ),
		Window( "downtown.window018", -1010f, -1512f, 80f, 0f, 24f, 88f ),
		Window( "downtown.window019", 194f, 964f, 72f, 90f, 163.25f, 72f ),
		Window( "downtown.window020", 478f, 964f, 72f, 90f, 163.25f, 72f ),
		Window( "downtown.window021", -796f, 1386f, 314f, 90f, 128f, 76f ),
		Window( "downtown.window022", -853.5f, 1298.5f, 464f, 0f, 100f, 96f ),
		Window( "downtown.window023", -853.5f, 1298.5f, 608f, 0f, 100f, 96f ),
		Window( "downtown.window024", -616f, 1386f, 314f, 90f, 128f, 76f ),
		Window( "downtown.window025", -436f, 1386f, 314f, 90f, 128f, 76f ),
		Window( "downtown.window026", 176f, 1899.5f, 64f, 90f, 56f, 96f ),
		Window( "downtown.window027", 1516.5f, 28f, 288f, 0f, 48f, 64f ),
		Window( "downtown.window028", 1516.5f, 156f, 288f, 0f, 48f, 64f ),
		Window( "downtown.window029", 1516.5f, 28f, 448f, 0f, 48f, 64f ),
		Window( "downtown.window030", 1516.5f, 156f, 448f, 0f, 48f, 64f ),
		Window( "downtown.window031", 1924f, -48f, 64f, 0f, 24f, 88f ),
		Window( "downtown.window032", 1924f, 112f, 64f, 0f, 24f, 88f ),
		Window( "downtown.window033", -5652.5f, 4556f, 122f, 0f, 184f, 76f ),
		Window( "downtown.window034", -5652.5f, 4772f, 122f, 0f, 184f, 76f ),
		Window( "downtown.window035", -5404f, 5020.5f, 122f, 90f, 184f, 76f ),
		Window( "downtown.window036", -5188f, 5020.5f, 122f, 90f, 184f, 76f ),
		Window( "downtown.window037", -4284.5f, 4484f, 76f, 0f, 32f, 64f ),
		Window( "downtown.window038", -4284.5f, 4520f, 76f, 0f, 32f, 64f ),
		Window( "downtown.window039", -4284.5f, 4556f, 76f, 0f, 32f, 64f ),
		Window( "downtown.window040", -4284f, 4636f, 76f, 0f, 48f, 64f ),
		Window( "downtown.window041", -4284f, 4868f, 76f, 0f, 48f, 64f ),
		Window( "downtown.window042", -4284.5f, 4948f, 76f, 0f, 32f, 64f ),
		Window( "downtown.window043", -4284.5f, 4984f, 76f, 0f, 32f, 64f ),
		Window( "downtown.window044", -4284.5f, 5020f, 76f, 0f, 32f, 64f ),
		Window( "downtown.window045", -4236f, 5067.5f, 76f, 90f, 32f, 64f ),
		Window( "downtown.window046", -4164f, 5067.5f, 76f, 90f, 32f, 64f ),
		Window( "downtown.window047", -4092f, 5067.5f, 76f, 90f, 32f, 64f ),
		Window( "downtown.window048", -4020f, 5067.5f, 76f, 90f, 32f, 64f ),
		Window( "downtown.window049", -3300f, 2818f, 78f, 90f, 176f, 60f ),
		Window( "downtown.window050", -78f, -2134.5f, 81f, 90f, 60f, 68f ),
		Window( "downtown.window051", 78f, -2134.5f, 81f, 90f, 60f, 68f ),
		Window( "downtown.window052", 306f, -2134.5f, 81f, 90f, 60f, 68f ),
		Window( "downtown.window053", 462f, -2134.5f, 81f, 90f, 60f, 68f ),
		Window( "downtown.window054", -4200f, 5067.5f, 76f, 90f, 32f, 64f ),
		Window( "downtown.window055", -4056f, 5067.5f, 76f, 90f, 32f, 64f ),
	} );

	internal static IReadOnlyList<DowntownOpening> Surveyed { get; } = BuildSurveyed();

	internal static bool IsExtraSingle( DowntownOpening opening ) =>
		opening.Kind == DowntownOpeningKind.Door && opening.Id?.StartsWith( "downtown.single", StringComparison.Ordinal ) == true;

	private static IReadOnlyList<DowntownOpening> BuildSurveyed()
	{
		var rows = new List<DowntownOpening>( All.Count + 24 + 2 * DowntownDoubleFrameCandidates.Measured.Count );
		foreach ( var opening in All )
		{
			// Metal jambs in single-material.csv. Ignore threshold-only samples.
			rows.Add( opening.Id is "downtown.door018" or "downtown.door020" or "downtown.door043" or "downtown.door045"
				? opening with { Style = DowntownDoorStyle.Metal } : opening );
		}

		// Downtown-single-frames.csv candidate numbers. Coordinates are at the floor.
		rows.AddRange( new DowntownOpening[]
		{
			Single( "downtown.single128", -4932f, 6256f, 16f, 0f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single129", -4848f, 6572f, 16f, 90f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single132", -4732f, 6256f, 16f, 0f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single133", -4688f, 6572f, 16f, 90f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single135", -4592f, 6572f, 16f, 90f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single136", -4640f, 6572f, 16f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single137", -4532f, 6616f, 16f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single139", -4532f, 6856f, 16f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single141", -4344f, 6652f, 16f, 90f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single145", -3676f, 6512f, 16f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single148", -3624f, 6444f, 16f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single150", -3508f, 6392f, 160f, 0f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single152", -3224f, 6164f, 160f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single154", -3224f, 6444f, 16f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single156", -3224f, 6444f, 160f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single158", -3224f, 6572f, 16f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single159", -2720f, 420f, 0f, 90f, DowntownHinge.Left, DowntownDoorStyle.Metal ),
			Single( "downtown.single194", -696f, -2756f, 16f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
			Single( "downtown.single236", 1092f, 1024f, 0f, 0f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single237", 1144f, 1148f, 0f, 90f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single239", 1472f, 1116f, 160f, 90f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single242", 1508f, 944f, 0f, 0f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
			Single( "downtown.single243", 1660f, 2732f, 432f, 90f, DowntownHinge.Left, DowntownDoorStyle.Metal ),
			Single( "downtown.single252", 2308f, 980f, -32f, 0f, DowntownHinge.Left, DowntownDoorStyle.Metal ),
		} );
		DowntownDoubleFrameCandidates.AppendLeaves( rows );
		return rows.AsReadOnly();
	}

	// Additional closed sites confirmed by independent jamb and sweep traces.
	internal static IReadOnlyList<DowntownOpening> InsetSingles { get; } = Array.AsReadOnly( new DowntownOpening[]
	{
		Single( "downtown.single183", -772f, 1668f, 240f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
		Single( "downtown.single185", -772f, 1668f, 384f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
		Single( "downtown.single187", -772f, 1668f, 528f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
		Single( "downtown.single189", -716f, 1244f, 384f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
		Single( "downtown.single191", -716f, 1244f, 528f, 90f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
		Single( "downtown.single196", -652f, 1092f, 384f, 0f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
		Single( "downtown.single198", -652f, 1092f, 528f, 0f, DowntownHinge.Left, DowntownDoorStyle.Wood ),
		Single( "downtown.single205", -572f, 1668f, 240f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
		Single( "downtown.single207", -572f, 1668f, 384f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
		Single( "downtown.single209", -572f, 1668f, 528f, 0f, DowntownHinge.Right, DowntownDoorStyle.Wood ),
	} );

	private static DowntownOpening Single( string id, float x, float y, float floor, float yaw, DowntownHinge hinge, DowntownDoorStyle style ) =>
		new DowntownOpening( id, new Vector3( x, y, floor + 54f ), Rotation.FromYaw( yaw ),
			// Match the original leaf clearance so the rotating thickness clears the jamb.
			new Vector3( 2f, 45f, 107f ), hinge, DowntownOpeningKind.Door ) { Style = style };

	private static DowntownOpening Door( string id, float x, float y, float z, float yaw, float width, float height )
	{
		// Swept fit at the left hinge. Allow 1.5 units per jamb and 0.5 at top and bottom.
		return new DowntownOpening( id, new Vector3( x, y, z ), Rotation.FromYaw( yaw ),
			new Vector3( 2f, width - 3f, height - 1f ), DowntownHinge.Left, DowntownOpeningKind.Door );
	}

	private static DowntownOpening Window( string id, float x, float y, float z, float yaw, float width, float height )
	{
		return new DowntownOpening( id, new Vector3( x, y, z ), Rotation.FromYaw( yaw ),
			new Vector3( 1f, width - 1f, height - 1f ), DowntownHinge.None, DowntownOpeningKind.Window );
	}

	/// <summary>Validate the complete authored set before placing any objects.</summary>
	internal static bool TryValidate( IReadOnlyList<DowntownOpening> openings, out string error )
	{
		error = "Missing Downtown opening list.";
		if ( openings is null ) return false;

		var ids = new HashSet<string>( StringComparer.Ordinal );
		var centers = new HashSet<Vector3>();
		foreach ( var opening in openings )
		{
			error = "Invalid or duplicate Downtown opening ID.";
			if ( !AddonMetadata.ValidId( opening.Id ) || !ids.Add( opening.Id ) ) return false;

			error = $"Invalid or repeated center for {opening.Id}.";
			if ( !opening.Center.IsFinite || !centers.Add( opening.Center ) ) return false;

			error = $"Invalid rotation for {opening.Id}.";
			var q = opening.Rotation;
			var lengthSquared = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
			if ( !float.IsFinite( lengthSquared ) || MathF.Abs( lengthSquared - 1f ) > 0.001f ) return false;

			error = $"Invalid dimensions for {opening.Id}.";
			var size = opening.Size;
			if ( !size.IsFinite || size.x <= 0 || size.y <= 0 || size.z <= 0 ) return false;

			error = $"Invalid kind or hinge for {opening.Id}.";
			if ( opening.Style is not (DowntownDoorStyle.Unspecified or DowntownDoorStyle.Wood or DowntownDoorStyle.Metal)
				|| opening.Kind != DowntownOpeningKind.Door && opening.Style != DowntownDoorStyle.Unspecified ) return false;
			if ( opening.Kind == DowntownOpeningKind.Door )
			{
				if ( opening.Hinge is not (DowntownHinge.Left or DowntownHinge.Right)
					|| !float.IsFinite( opening.PivotOffset ) || opening.PivotOffset <= 0f ) return false;
			}
			else if ( opening.Kind != DowntownOpeningKind.Window || opening.Hinge != DowntownHinge.None ) return false;
		}

		error = null;
		return true;
	}
}

// Measured double frames and their closed leaves.
internal static class DowntownDoubleFrameCandidates
{
	// FloorMidpoint is the midpoint of the two surveyed hinge pins. Source is provenance only.
	internal readonly record struct Frame( string Id, Vector3 FloorMidpoint, float NormalYaw, int Source, DowntownDoorStyle Style = DowntownDoorStyle.Metal )
	{
		// Preserve the measured lane centres while insetting the working hinges.
		internal Leaf Left => new Leaf( Id + "_left", new Vector3( 0f, 24f, 54f ), DowntownHinge.Left );
		internal Leaf Right => new Leaf( Id + "_right", new Vector3( 0f, -24f, 54f ), DowntownHinge.Right );
	}

	internal readonly record struct Leaf( string Id, Vector3 CenterFromFloorMidpoint, DowntownHinge Hinge )
	{
		// 96 × 108 aperture. Leave 1.5 units at each jamb, 3 at the seam and 0.5 above and below.
		internal Vector3 FinishedSize => new Vector3( 2f, 45f, 107f );
	}

	// Downtown-double-frames.csv, original one-based row IDs. Outer frames are 104 x 8 x 112.
	// Preserve these IDs even if a frame is excluded from a later clearance survey.
	internal static IReadOnlyList<Frame> Measured { get; } = Array.AsReadOnly( new Frame[]
	{
		new Frame( "downtown.pair001", new Vector3( -5920f, 1340f, 8f ), 90f, 464 ),
		new Frame( "downtown.pair002", new Vector3( -5564f, 608f, 8f ), 0f, 484 ),
		new Frame( "downtown.pair003", new Vector3( -5328f, 716f, 8f ), 90f, 484 ),
		new Frame( "downtown.pair004", new Vector3( -4284f, 4751.96f, 0f ), 0f, 482 ),
		new Frame( "downtown.pair005", new Vector3( -3780f, 1720f, 0f ), 0f, 488 ),
		new Frame( "downtown.pair006", new Vector3( -3200f, 1980f, 0f ), 90f, 488 ),
		new Frame( "downtown.pair007", new Vector3( -3076f, 1856f, 0f ), 0f, 488 ),
		new Frame( "downtown.pair008", new Vector3( -2008f, 436f, 0f ), 90f, 488 ),
		new Frame( "downtown.pair009", new Vector3( -1596f, -464f, 200f ), 0f, 488 ),
		new Frame( "downtown.pair010", new Vector3( -1496f, -1372f, -160f ), 90f, 476 ),
		new Frame( "downtown.pair011", new Vector3( -1472f, 388f, 32f ), 90f, 488 ),
		new Frame( "downtown.pair012", new Vector3( -1336f, -116f, 32f ), 90f, 488 ),
		new Frame( "downtown.pair013", new Vector3( -1276f, -1592f, 16f ), 0f, 477 ),
		new Frame( "downtown.pair014", new Vector3( -1012f, -1592f, 16f ), 0f, 477 ),
		new Frame( "downtown.pair015", new Vector3( -960f, 444f, 0f ), 90f, 473 ),
		new Frame( "downtown.pair016", new Vector3( 684f, -2383.90f, 0f ), 0f, 463 ),
		new Frame( "downtown.pair017", new Vector3( 996f, -1951.90f, 0f ), 0f, 463 ),
		new Frame( "downtown.pair018", new Vector3( 1820f, -180f, 224f ), 0f, 479 ),
		new Frame( "downtown.pair019", new Vector3( 1924f, -640f, 384f ), 0f, 483 ),
		new Frame( "downtown.pair020", new Vector3( 1924f, 32f, 0f ), 0f, 470 ),
		new Frame( "downtown.pair021", new Vector3( 1956f, -180f, 224f ), 0f, 479 ),
		new Frame( "downtown.pair022", new Vector3( 1956f, -180f, 384f ), 0f, 483 ),
		new Frame( "downtown.pair023", new Vector3( 2040f, -412f, 384f ), 90f, 483 ),
		new Frame( "downtown.pair024", new Vector3( 2040f, 260f, 0f ), 90f, 470 ),
		new Frame( "downtown.pair025", new Vector3( 2040f, 260f, 224f ), 90f, 479 ),
		new Frame( "downtown.pair026", new Vector3( 2040f, 260f, 384f ), 90f, 483 ),
	} );

	internal static IReadOnlyList<Frame> InsetPairs { get; } = Array.AsReadOnly( new Frame[]
	{
		new Frame( "downtown.pair027", new Vector3( -864f, -1980f, 16f ), 90f, 165, DowntownDoorStyle.Wood ),
		new Frame( "downtown.pair028", new Vector3( -864f, -1220f, 16f ), 90f, 167, DowntownDoorStyle.Wood ),
		new Frame( "downtown.pair029", new Vector3( 496f, 1908f, 0f ), 90f, 223, DowntownDoorStyle.Metal ),
		new Frame( "downtown.pair030", new Vector3( 652f, 1435.96f, 0f ), 0f, 227, DowntownDoorStyle.Metal ),
		new Frame( "downtown.pair031", new Vector3( 668f, -1719.9f, 0f ), 0f, 231, DowntownDoorStyle.Metal ),
	} );

	// Downtown-hinges.csv double=True gives 52 metal hinge pins for the 26 frames.
	// The host still checks both leaves before creating either.
	internal static IReadOnlyList<DowntownFit.Pair> ApprovedPairs { get; } = BuildApprovedPairs();

	private static IReadOnlyList<DowntownFit.Pair> BuildApprovedPairs()
	{
		var pairs = new List<DowntownFit.Pair>( Measured.Count );
		foreach ( var frame in Measured )
			pairs.Add( new DowntownFit.Pair( frame.Id, frame.FloorMidpoint, frame.NormalYaw ) );
		return pairs.AsReadOnly();
	}


	internal static void AppendLeaves( List<DowntownOpening> rows )
	{
		foreach ( var frame in Measured )
			AppendFrame( rows, frame );
	}

	internal static DowntownOpening Closed( Frame frame, Leaf leaf )
	{
		var pose = new Transform( frame.FloorMidpoint, Rotation.FromYaw( frame.NormalYaw ) );
		return new DowntownOpening( leaf.Id, pose.PointToWorld( leaf.CenterFromFloorMidpoint ),
			pose.Rotation, leaf.FinishedSize, leaf.Hinge, DowntownOpeningKind.Door ) { Style = frame.Style };
	}

	internal static void AppendFrame( List<DowntownOpening> rows, Frame frame )
	{
		rows.Add( Closed( frame, frame.Left ) );
		rows.Add( Closed( frame, frame.Right ) );
	}
}
