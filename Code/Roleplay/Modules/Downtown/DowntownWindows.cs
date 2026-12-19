using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext;

/// <summary>Scene-local window factory. DowntownOverlay owns the exact roots after a successful spawn.</summary>
internal sealed class DowntownWindows : GameObjectSystem<DowntownWindows>
{
	private const string GlassPath = "materials/glass/glass_c.vmat";
	internal const float GlassThickness = .3f;
	private readonly Dictionary<string, (MapInstance Map, DowntownOpening Opening, GameObject Root)> panes = new( StringComparer.Ordinal );
	private bool creating;

	// Measured independently from the map's wall edges. Recheck the full
	// frame on each map load before adding glass to raised openings.
	private static readonly DowntownOpening[] RaisedPanes =
	{
		Pane( "downtown.window056", -7676f, 2824f, -52f, 90f, 72f, 72f ),
		Pane( "downtown.window057", -7396f, 2824f, -52f, 90f, 72f, 72f ),
		Pane( "downtown.window058", -2941f, 928f, 176f, 0f, 128f, 64f ),
		Pane( "downtown.window059", -2941f, 1088f, 176f, 0f, 160f, 64f ),
		Pane( "downtown.window060", -3728f, 1525f, 80f, 90f, 40f, 72f ),
		Pane( "downtown.window061", -3632f, 1525f, 80f, 90f, 40f, 72f ),
		Pane( "downtown.window062", -2941f, 1248f, 176f, 0f, 128f, 64f ),
		Pane( "downtown.window063", -3288f, 1340f, 392f, 90f, 48f, 80f ),
		Pane( "downtown.window064", -3192f, 1340f, 392f, 90f, 48f, 80f ),
		Pane( "downtown.window065", -3096f, 1340f, 392f, 90f, 48f, 80f ),
		Pane( "downtown.window066", -3000f, 1340f, 392f, 90f, 48f, 80f ),
		Pane( "downtown.window067", -3520f, 1525f, 80f, 90f, 40f, 72f ),
		Pane( "downtown.window068", -3392f, 1525f, 80f, 90f, 40f, 72f ),
		Pane( "downtown.window069", -3152f, 1525f, 80f, 90f, 40f, 72f ),
		Pane( "downtown.window070", 0f, -4941f, -376f, 90f, 175f, 48f ),
		Pane( "downtown.window071", -969f, -2992f, 80f, 0f, 40f, 104f ),
		Pane( "downtown.window072", -944f, -3017f, 80f, 90f, 40f, 104f ),
		Pane( "downtown.window073", -969f, -2784f, 80f, 0f, 40f, 104f ),
		Pane( "downtown.window074", -896f, -3017f, 80f, 90f, 40f, 104f ),
		Pane( "downtown.window075", -848f, -3017f, 80f, 90f, 40f, 104f ),
		Pane( "downtown.window076", -800f, -3017f, 80f, 90f, 40f, 104f ),
		Pane( "downtown.window077", -752f, -3017f, 80f, 90f, 40f, 104f ),
		Pane( "downtown.window078", -704f, -3017f, 80f, 90f, 40f, 104f ),
		Pane( "downtown.window079", -544f, -1218f, 216f, 90f, 48f, 80f ),
		Pane( "downtown.window080", -544f, -1218f, 360f, 90f, 48f, 80f ),
		Pane( "downtown.window081", -301f, -1935f, 284f, 0f, 34f, 98f ),
		Pane( "downtown.window082", -301f, -1898f, 284f, 0f, 32f, 98f ),
		Pane( "downtown.window083", -301f, -1935f, 384f, 0f, 34f, 98f ),
		Pane( "downtown.window084", -301f, -1898f, 384f, 0f, 32f, 98f ),
		Pane( "downtown.window085", -301f, -1862f, 284f, 0f, 32f, 98f ),
		Pane( "downtown.window086", -301f, -1825f, 284f, 0f, 34f, 98f ),
		Pane( "downtown.window087", -301f, -1862f, 384f, 0f, 32f, 98f ),
		Pane( "downtown.window088", -301f, -1825f, 384f, 0f, 34f, 98f ),
		Pane( "downtown.window089", -301f, -1615f, 284f, 0f, 34f, 98f ),
		Pane( "downtown.window090", -301f, -1578f, 284f, 0f, 32f, 98f ),
		Pane( "downtown.window091", -301f, -1615f, 384f, 0f, 34f, 98f ),
		Pane( "downtown.window092", -301f, -1578f, 384f, 0f, 32f, 98f ),
		Pane( "downtown.window093", -301f, -1542f, 284f, 0f, 32f, 98f ),
		Pane( "downtown.window094", -301f, -1505f, 284f, 0f, 34f, 98f ),
		Pane( "downtown.window095", -301f, -1542f, 384f, 0f, 32f, 98f ),
		Pane( "downtown.window096", -301f, -1505f, 384f, 0f, 34f, 98f ),
		Pane( "downtown.window097", -288f, -1250f, 216f, 90f, 48f, 80f ),
		Pane( "downtown.window098", -288f, -1250f, 360f, 90f, 48f, 80f ),
		Pane( "downtown.window099", -416f, -1218f, 216f, 90f, 48f, 80f ),
		Pane( "downtown.window100", -416f, -1218f, 360f, 90f, 48f, 80f ),
		Pane( "downtown.window101", -176f, -1281f, 352f, 90f, 66f, 128f ),
		Pane( "downtown.window102", -176f, -1281f, 496f, 90f, 66f, 128f ),
		Pane( "downtown.window103", 64f, -1281f, 352f, 90f, 96f, 128f ),
		Pane( "downtown.window104", 64f, -1281f, 496f, 90f, 96f, 128f ),
		Pane( "downtown.window105", 320f, -1281f, 352f, 90f, 96f, 128f ),
		Pane( "downtown.window106", 320f, -1281f, 496f, 90f, 96f, 128f ),
		Pane( "downtown.window107", 560f, -1281f, 352f, 90f, 66f, 128f ),
		Pane( "downtown.window108", 560f, -1281f, 496f, 90f, 66f, 128f ),
		Pane( "downtown.window109", 672f, -1250f, 216f, 90f, 48f, 80f ),
		Pane( "downtown.window110", 672f, -1250f, 360f, 90f, 48f, 80f ),
		Pane( "downtown.window111", 800f, -1218f, 216f, 90f, 48f, 80f ),
		Pane( "downtown.window112", 800f, -1218f, 360f, 90f, 48f, 80f ),
		Pane( "downtown.window113", 928f, -1218f, 216f, 90f, 48f, 80f ),
		Pane( "downtown.window114", 928f, -1218f, 360f, 90f, 48f, 80f ),
		Pane( "downtown.window115", -1652f, 450f, 196f, 90f, 88f, 88f ),
		Pane( "downtown.window116", -1292f, 450f, 196f, 90f, 88f, 88f ),
		Pane( "downtown.window117", -1652f, 450f, 376f, 90f, 88f, 64f ),
		Pane( "downtown.window118", -1292f, 450f, 376f, 90f, 88f, 64f ),
		Pane( "downtown.window119", -1652f, 450f, 516f, 90f, 88f, 24f ),
		Pane( "downtown.window120", -1472f, 450f, 516f, 90f, 208f, 24f ),
		Pane( "downtown.window121", -1292f, 450f, 516f, 90f, 88f, 24f ),
		Pane( "downtown.window122", -1652f, 450f, 676f, 90f, 88f, 24f ),
		Pane( "downtown.window123", -1292f, 450f, 676f, 90f, 88f, 24f ),
		Pane( "downtown.window124", -880f, 67f, 156f, 90f, 144f, 24f ),
		Pane( "downtown.window125", 152f, 964f, 134f, 90f, 80f, 29f ),
		Pane( "downtown.window126", 236f, 964f, 134f, 90f, 80f, 29f ),
		Pane( "downtown.window127", -2244f, 2311f, 160f, 0f, 48f, 56f ),
		Pane( "downtown.window128", -2244f, 2361f, 160f, 0f, 48f, 56f ),
		Pane( "downtown.window129", -1076f, 2311f, 160f, 0f, 48f, 56f ),
		Pane( "downtown.window130", -1076f, 2361f, 160f, 0f, 48f, 56f ),
		Pane( "downtown.window131", 1554f, -727f, 496f, 0f, 95f, 24f ),
		Pane( "downtown.window132", 1591f, -974f, 496f, 90f, 62f, 24f ),
		Pane( "downtown.window133", 1659f, -974f, 496f, 90f, 66f, 24f ),
		Pane( "downtown.window134", 1554f, -628f, 496f, 0f, 95f, 24f ),
		Pane( "downtown.window135", 1554f, -532f, 496f, 0f, 88f, 24f ),
		Pane( "downtown.window136", 1554f, -440f, 496f, 0f, 88f, 24f ),
		Pane( "downtown.window137", 1556f, 485f, 336f, 0f, 66f, 24f ),
		Pane( "downtown.window138", 1556f, 553f, 336f, 0f, 62f, 24f ),
		Pane( "downtown.window139", 1591f, 588f, 336f, 90f, 62f, 24f ),
		Pane( "downtown.window140", 1659f, 588f, 336f, 90f, 66f, 24f ),
		Pane( "downtown.window141", 1591f, 588f, 496f, 90f, 62f, 24f ),
		Pane( "downtown.window142", 1659f, 588f, 496f, 90f, 66f, 24f ),
		Pane( "downtown.window143", 2180f, 485f, 496f, 0f, 66f, 24f ),
		Pane( "downtown.window144", 2180f, 553f, 496f, 0f, 62f, 24f ),
		Pane( "downtown.window145", -6849f, 7072f, 120f, 0f, 40f, 40f ),
		Pane( "downtown.window146", 61f, 4000f, 112f, 0f, 56f, 128f ),
		// Upper floors, transoms and storefronts measured separately. Allow
		// an additional quarter unit per edge on the fractional wall cuts.
		Pane( "downtown.window147", -1299f, -1088f, 352f, 0f, 176f, 128f, 1.5f ),
		Pane( "downtown.window148", -1184f, -1235f, 352f, 90f, 128f, 128f, 1.5f ),
		Pane( "downtown.window149", -1024f, -1235f, 352f, 90f, 128f, 128f, 1.5f ),
		Pane( "downtown.window150", -864f, -1235f, 352f, 90f, 128f, 128f, 1.5f ),
		Pane( "downtown.window151", -704f, -1235f, 352f, 90f, 128f, 128f, 1.5f ),
		Pane( "downtown.window152", -1299f, -896f, 352f, 0f, 144f, 128f, 1.5f ),
		Pane( "downtown.window153", -1299f, -720f, 352f, 0f, 144f, 128f, 1.5f ),
		Pane( "downtown.window154", -868f, 53f, 368f, 90f, 248f, 128f, 1.5f ),
		Pane( "downtown.window155", -672f, 1611f, 304f, 90f, 192f, 128f, 1.5f ),
		Pane( "downtown.window156", -157f, 1477f, 310f, 0f, 170f, 140f, 1.5f ),
		Pane( "downtown.window157", -157f, 1477f, 454f, 0f, 170f, 140f, 1.5f ),
		Pane( "downtown.window158", -200f, 1163f, 944f, 90f, 192f, 128f, 1.5f ),
		Pane( "downtown.window159", 176f, 907f, 272f, 90f, 192f, 128f, 1.5f ),
		Pane( "downtown.window160", 176f, 907f, 416f, 90f, 192f, 128f, 1.5f ),
		Pane( "downtown.window161", 71f, 1408f, 168f, 0f, 160f, 128f, 1.5f ),
		Pane( "downtown.window162", 476f, 1571f, 64f, 90f, 152f, 128f, 1.5f ),
		Pane( "downtown.window163", 400f, 1707f, 272f, 90f, 240f, 128f, 1.5f ),
		Pane( "downtown.window164", 400f, 1707f, 416f, 90f, 240f, 128f, 1.5f ),
		Pane( "downtown.window165", -200f, 1781f, 944f, 90f, 192f, 128f, 1.5f ),
		Pane( "downtown.window166", 176f, 1909f, 272f, 90f, 192f, 128f, 1.5f ),
		Pane( "downtown.window167", 176f, 1909f, 416f, 90f, 192f, 128f, 1.5f ),
		Pane( "downtown.window168", 1632f, -29f, 288f, 90f, 224f, 128f, 1.5f ),
		Pane( "downtown.window169", 1632f, -29f, 448f, 90f, 224f, 128f, 1.5f ),
		Pane( "downtown.window170", 1728f, 1827f, 208f, 90f, 160f, 128f, 1.5f ),
		Pane( "downtown.window171", -7957f, 4740f, 240f, 0f, 232f, 128f, 1.5f ),
		Pane( "downtown.window172", 1554f, -922.5f, 434f, 0f, 91f, 92f, 1.5f ),
		Pane( "downtown.window173", 1554f, -825.5f, 434f, 0f, 95f, 92f, 1.5f ),
		Pane( "downtown.window174", 1554f, -726.5f, 434f, 0f, 95f, 92f, 1.5f ),
		Pane( "downtown.window175", 1591f, -974f, 434f, 90f, 62f, 92f, 1.5f ),
		Pane( "downtown.window176", 1659f, -974f, 434f, 90f, 66f, 92f, 1.5f ),
		Pane( "downtown.window177", 1554f, -627.5f, 434f, 0f, 95f, 92f, 1.5f ),
		Pane( "downtown.window178", 1554f, -532f, 434f, 0f, 88f, 92f, 1.5f ),
		Pane( "downtown.window179", 1554f, -440f, 434f, 0f, 88f, 92f, 1.5f ),
		Pane( "downtown.window180", 1556f, 485f, 274f, 0f, 66f, 92f, 1.5f ),
		Pane( "downtown.window181", 1556f, 553f, 274f, 0f, 62f, 92f, 1.5f ),
		Pane( "downtown.window182", 1556f, 485f, 434f, 0f, 66f, 92f, 1.5f ),
		Pane( "downtown.window183", 1556f, 553f, 434f, 0f, 62f, 92f, 1.5f ),
		Pane( "downtown.window184", 1591f, 588f, 274f, 90f, 62f, 92f, 1.5f ),
		Pane( "downtown.window185", 1659f, 588f, 274f, 90f, 66f, 92f, 1.5f ),
		Pane( "downtown.window186", 1591f, 588f, 434f, 90f, 62f, 92f, 1.5f ),
		Pane( "downtown.window187", 1659f, 588f, 434f, 90f, 66f, 92f, 1.5f ),
		Pane( "downtown.window188", -301f, -1935f, 484.5f, 0f, 34f, 99f, 1.5f ),
		Pane( "downtown.window189", -301f, -1898f, 484.5f, 0f, 32f, 99f, 1.5f ),
		Pane( "downtown.window190", -301f, -1862f, 484.5f, 0f, 32f, 99f, 1.5f ),
		Pane( "downtown.window191", -301f, -1825f, 484.5f, 0f, 34f, 99f, 1.5f ),
		Pane( "downtown.window192", -301f, -1615f, 484.5f, 0f, 34f, 99f, 1.5f ),
		Pane( "downtown.window193", -301f, -1578f, 484.5f, 0f, 32f, 99f, 1.5f ),
		Pane( "downtown.window194", -301f, -1542f, 484.5f, 0f, 32f, 99f, 1.5f ),
		Pane( "downtown.window195", -301f, -1505f, 484.5f, 0f, 34f, 99f, 1.5f ),
		Pane( "downtown.window196", 1554f, -922.5f, 496f, 0f, 91f, 24f, 1.5f ),
		Pane( "downtown.window197", 1554f, -825.5f, 496f, 0f, 95f, 24f, 1.5f ),
		Pane( "downtown.window198", -1076f, -543f, 108f, 90f, 152f, 41f, 1.5f ),
		Pane( "downtown.window199", -3224f, 2424f, -156f, 0f, 128f, 25f, 1.5f ),
		Pane( "downtown.window200", 2180f, 485f, 434f, 0f, 66f, 92f, 1.5f ),
		Pane( "downtown.window201", 2180f, 553f, 434f, 0f, 62f, 92f, 1.5f ),
		Pane( "downtown.window202", 2077f, 588f, 434f, 90f, 66f, 92f, 1.5f ),
		Pane( "downtown.window203", 2145f, 588f, 434f, 90f, 62f, 92f, 1.5f ),
		Pane( "downtown.window204", -2296f, 960f, 68f, 90f, 41.6f, 82.5f, 1f ),
		Pane( "downtown.window205", -2512f, 1160f, 340f, 0f, 40f, 48f, 1f ),
		Pane( "downtown.window206", -2512f, 1160f, 204f, 0f, 40f, 48f, 1f ),
		Pane( "downtown.window207", -2496f, 1160f, 68f, 0f, 41.6f, 82.5f, 1f ),
		Pane( "downtown.window208", -2296f, 944f, 204f, 90f, 40f, 48f, 1f ),
		Pane( "downtown.window209", -2296f, 944f, 340f, 90f, 40f, 48f, 1f ),
		Pane( "downtown.window210", -2192f, 944f, 204f, 90f, 40f, 48f, 1f ),
		Pane( "downtown.window211", -2192f, 944f, 340f, 90f, 40f, 48f, 1f ),
		Pane( "downtown.window212", -2496f, 1264f, 68f, 0f, 41.6f, 82.5f, 1f ),
		Pane( "downtown.window213", -2512f, 1264f, 204f, 0f, 40f, 48f, 1f ),
		Pane( "downtown.window214", -2512f, 1264f, 340f, 0f, 40f, 48f, 1f ),
		Pane( "downtown.recess215", -2442f, 1456f, 212f, 0f, 96f, 72f, 1f ),
		Pane( "downtown.recess216", -2442f, 1456f, 348f, 0f, 96f, 72f, 1f ),
		Pane( "downtown.recess217", -2442f, 1616f, 212f, 0f, 96f, 72f, 1f ),
		Pane( "downtown.recess218", -2442f, 1616f, 348f, 0f, 96f, 72f, 1f ),
		Pane( "downtown.window219", -3680f, 1792f, 224f, 90f, 120f, 120f, 1f ),
		Pane( "downtown.window220", -2952f, 1570f, 72f, 0f, 88f, 100f, 1f ),
		Pane( "downtown.window221", -2952f, 1662f, 72f, 0f, 88f, 100f, 1f ),
		Pane( "downtown.window222", -2952f, 1248f, 72f, 0f, 120f, 72f, 1f ),
		Pane( "downtown.window223", -2952f, 928f, 72f, 0f, 120f, 72f, 1f ),
		Pane( "downtown.window224", -3264.25f, 2570f, 64f, 90f, 256.5f, 96f, 1f ),
		Pane( "downtown.recess225", -2944f, 2832f, 79.5f, 0f, 156f, 61f, 1f ),
		Pane( "downtown.window226", -1912.59f, 1103f, 142f, 90f, 56f, 44f, 1f ),
		Pane( "downtown.window227", -1800.59f, 1103f, 142f, 90f, 56f, 44f, 1f ),
		Pane( "downtown.window228", -1304.59f, 1103f, 142f, 90f, 56f, 44f, 1f ),
		Pane( "downtown.window229", -1192.59f, 1103f, 142f, 90f, 56f, 44f, 1f ),
		Pane( "downtown.recess230", -1912f, 1092f, 304f, 90f, 48f, 80f, 1f ),
		Pane( "downtown.recess231", -1800f, 1092f, 304f, 90f, 48f, 80f, 1f ),
		Pane( "downtown.recess232", -1304f, 1092f, 304f, 90f, 48f, 80f, 1f ),
		Pane( "downtown.recess233", -1192f, 1092f, 304f, 90f, 48f, 80f, 1f ),
		Pane( "downtown.window234", -1684.8f, 1161f, 353.78f, 90f, 25.6f, 52.22f, 2f ),
		Pane( "downtown.window235", -1564.8f, 1161f, 353.78f, 90f, 25.6f, 52.22f, 2f ),
		Pane( "downtown.window236", -1444.8f, 1161f, 353.78f, 90f, 25.6f, 52.22f, 2f ),
		Pane( "downtown.recess237", -864f, -1213f, 88f, 90f, 128f, 144f, 4.5f ),
		Pane( "downtown.window238", -904f, -1216f, 144f, 90f, 44f, 28f, 2f ),
		Pane( "downtown.window239", -864f, -1216f, 144f, 90f, 28f, 28f, 2f ),
		Pane( "downtown.window240", -824f, -1216f, 144f, 90f, 44f, 28f, 2f ),
		Pane( "downtown.window241", -864f, -1229f, 211f, 90f, 42f, 32f, 1f ),
		Pane( "downtown.window242", -864f, -1981f, 211f, 90f, 42f, 32f, 1f ),
		Pane( "downtown.window243", -736f, 364f, 64f, 0f, 100f, 92f, 4f ),
		Pane( "downtown.window244", -828f, 448f, 64f, 90f, 116f, 92f, 4f ),
		Pane( "downtown.window245", -1092f, 448f, 64f, 90f, 116f, 92f, 4f ),
		Pane( "downtown.window246", -736f, 260f, 64f, 0f, 100f, 92f, 4f ),
		Pane( "downtown.window247", -848f, 63f, 224f, 90f, 42f, 88f, 1f ),
		Pane( "downtown.window248", -737f, -48f, 224f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window249", -737f, -112f, 224f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window250", -737f, -224f, 224f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window251", -737f, -288f, 224f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window252", -737f, -400f, 224f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window253", -737f, -464f, 224f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window254", -737f, -48f, 368f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window255", -737f, -112f, 368f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window256", -737f, -224f, 368f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window257", -737f, -288f, 368f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window258", -737f, -400f, 368f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window259", -737f, -464f, 368f, 0f, 42f, 88f, 1f ),
		Pane( "downtown.window260", -912f, 63f, 224f, 90f, 42f, 88f, 1f ),
		Pane( "downtown.window261", 1088f, 1730f, 72f, 0f, 52f, 104f, 1f ),
		Pane( "downtown.window262", 1088f, 1098f, 80f, 0f, 76f, 64f, 1f ),
		Pane( "downtown.window263", 1088f, 950f, 80f, 0f, 76f, 64f, 1f ),
		Pane( "downtown.recess264", 1092f, 968f, 216f, 0f, 48f, 80f, 1f ),
		Pane( "downtown.recess265", 1092f, 1080f, 216f, 0f, 48f, 80f, 1f ),
		Pane( "downtown.window266", 1088f, 1854f, 72f, 0f, 52f, 104f, 1f ),
		Pane( "downtown.window267", 1116f, 1824f, 72f, 90f, 40f, 104f, 1f ),
		Pane( "downtown.window268", 1116f, 1760f, 72f, 90f, 40f, 104f, 1f ),
		Pane( "downtown.recess269", 1240f, 1915f, 200f, 90f, 42f, 73.33f, 1f ),
		Pane( "downtown.recess270", 1344f, 1915f, 200f, 90f, 42f, 73.33f, 1f ),
		Pane( "downtown.recess271", 1448f, 1915f, 200f, 90f, 42f, 73.33f, 1f ),
		Pane( "downtown.window272", -3736.5f, 5194f, 76f, 90f, 43f, 66f, 1f ),
		Pane( "downtown.window273", -3416.5f, 5194f, 76f, 90f, 43f, 66f, 1f ),
		Pane( "downtown.window274", -6336f, 7161f, 88f, 90f, 49.92f, 97.92f, 2f ),
		Pane( "downtown.window275", -6496f, 7161f, 88f, 90f, 49.92f, 97.92f, 2f ),
		Pane( "downtown.recess276", -6840f, 6687.96f, 128f, 0f, 120.5f, 24.51f, 2f ),
		Pane( "downtown.recess277", -5834f, 6847.96f, 128f, 0f, 128f, 32f, 1f ),
		Pane( "downtown.recess278", -5928f, 6401f, 104f, 90f, 32f, 64f, 1f ),
		Pane( "downtown.recess279", -6744f, 6401f, 104f, 90f, 32f, 64f, 1f ),
		Pane( "downtown.recess280", -6120f, 6412f, 104f, 90f, 96f, 80f, 1f ),
		Pane( "downtown.recess281", -6552f, 6412f, 104f, 90f, 96f, 80f, 1f ),
		Pane( "downtown.recess282", -7208f, 4511.96f, 104f, 0f, 104f, 72f, 2f ),
		Pane( "downtown.recess283", -7960f, 4723.96f, 248f, 0f, 104f, 72f, 2f ),
		Pane( "downtown.window284", -7862f, 4355f, 216.5f, 90f, 26f, 71f, 1f ),
		Pane( "downtown.window285", -7964f, 5217.96f, 233.5f, 0f, 50f, 41f, 1f ),
		Pane( "downtown.recess286", -7960f, 4991.96f, 272f, 0f, 120f, 24f, 2f ),
		Pane( "downtown.window287", -7964f, 5217.96f, 89.5f, 0f, 50f, 41f, 1f ),
		Pane( "downtown.window288", -5122f, 6044f, 93f, 90f, 60f, 102f, 1f ),
		Pane( "downtown.window289", -5054f, 6044f, 93f, 90f, 60f, 102f, 1f ),
		Pane( "downtown.window290", -5244f, 6219.75f, 73.5f, 0f, 12.5f, 18f, 1f ),
		Pane( "downtown.window291", -5244f, 6139.75f, 73.5f, 0f, 12.5f, 18f, 1f ),
		Pane( "downtown.window292", -5244f, 6819.75f, 73.5f, 0f, 12.5f, 18f, 1f ),
		Pane( "downtown.window293", -5244f, 6739.75f, 73.5f, 0f, 12.5f, 18f, 1f ),
		Pane( "downtown.recess294", -5248f, 6600f, 96f, 0f, 44f, 60f, 1f ),
		Pane( "downtown.recess295", -5248f, 6376f, 96f, 0f, 44f, 60f, 1f ),
		Pane( "downtown.recess296", -4820f, 6903f, 96f, 90f, 44f, 60f, 1f ),
		Pane( "downtown.recess297", -4616f, 6908f, 104f, 90f, 60f, 44f, 1f ),
		Pane( "downtown.recess298", -4297f, 6696f, 96f, 0f, 44f, 60f, 1f ),
		Pane( "downtown.recess299", -4297f, 6864f, 96f, 0f, 44f, 60f, 1f ),
		Pane( "downtown.recess300", -4296f, 6408f, 84f, 0f, 58f, 84f, 1f ),
		Pane( "downtown.recess301", -4832f, 6312f, 84f, 90f, 58f, 84f, 1f ),
		Pane( "downtown.window302", -5648f, 4196f, 56f, 0f, 64f, 104f, 1f ),
		Pane( "downtown.window303", -5648f, 4262f, 56f, 0f, 60f, 104f, 1f ),
		Pane( "downtown.window304", -5648f, 4076f, 56f, 0f, 64f, 104f, 1f ),
		Pane( "downtown.window305", -5648f, 3710f, 56f, 0f, 60f, 104f, 1f ),
		Pane( "downtown.window306", -5648f, 3644f, 56f, 0f, 64f, 104f, 1f ),
		Pane( "downtown.window307", -5648f, 3524f, 56f, 0f, 64f, 104f, 1f ),
		Pane( "downtown.recess308", -3232f, 5920f, 232f, 90f, 58.67f, 75.56f, 4f ),
		Pane( "downtown.recess309", -3360f, 5920f, 232f, 90f, 58.67f, 75.56f, 4f ),
		Pane( "downtown.recess310", -3488f, 5920f, 232f, 90f, 58.67f, 75.56f, 4f ),
		Pane( "downtown.recess311", -3616f, 5920f, 232f, 90f, 58.67f, 75.56f, 4f ),
		Pane( "downtown.window312", -5920.25f, 1332f, 202.47f, 90f, 42f, 32f, 2f ),
		Pane( "downtown.window313", -5920f, 1344f, 128f, 90f, 28f, 12f, 2f ),
		Pane( "downtown.window314", -5236f, 560f, 678.21f, 90f, 37.24f, 31.72f, 2f ),
		Pane( "downtown.window315", -5324f, 559f, 678.21f, 90f, 35.86f, 30.34f, 1f ),
		Pane( "downtown.window316", -5324f, 336f, 678.21f, 90f, 37.24f, 31.72f, 2f ),
		Pane( "downtown.window317", -5236f, 337f, 678.21f, 90f, 35.86f, 30.35f, 1f ),
		Pane( "downtown.window318", -5168f, 404f, 678.21f, 0f, 37.24f, 31.72f, 2f ),
		Pane( "downtown.window319", -5168f, 492f, 678.21f, 0f, 37.24f, 31.72f, 2f ),
		Pane( "downtown.window320", -5392f, 492f, 678.21f, 0f, 37.24f, 31.72f, 2f ),
		Pane( "downtown.window321", -5392f, 404f, 678.21f, 0f, 37.24f, 31.72f, 2f ),
		Pane( "downtown.window322", -5571.31f, 4956f, 252f, 90f, 88f, 168f, 4f ),
		Pane( "downtown.window323", -480f, 1727f, 936f, 90f, 94f, 106f, 4f ),
		Pane( "downtown.window324", -480f, 1216f, 936f, 90f, 96f, 108f, 4f ),
		Pane( "downtown.window325", -760f, 1152f, 944f, 90f, 45.33f, 76.44f, 2f ),
		Pane( "downtown.recess326", -760f, 1150f, 772f, 90f, 104f, 136f, 1f ),
		Pane( "downtown.recess327", -200f, 1150f, 772f, 90f, 104f, 136f, 1f ),
		Pane( "downtown.recess328", -480f, 1216f, 828f, 90f, 100f, 20f, 1f ),
		Pane( "downtown.recess329", -760f, 1791f, 944f, 90f, 44f, 74.67f, 1.5f ),
		Pane( "downtown.recess330", -200f, 1782f, 784f, 90f, 192f, 160f, 1f ),
		Pane( "downtown.recess331", -480f, 1727f, 828f, 90f, 100f, 20f, 4f ),
		Pane( "downtown.recess332", -760f, 1791f, 828f, 90f, 100f, 20f, 4.5f ),
		Pane( "downtown.window333", -480f, 1026f, 158f, 90f, 96f, 28f, 4f ),
		Pane( "downtown.window334", -374f, 1024f, 108f, 90f, 48f, 136f, 1f ),
		Pane( "downtown.window335", -586f, 1024f, 108f, 90f, 48f, 136f, 1f ),
		Pane( "downtown.recess336", -922f, 1104f, 79.97f, 0f, 96.02f, 95.93f, 6f ),
		Pane( "downtown.recess337", -720f, 904f, 81.97f, 90f, 88f, 91.94f, 1f ),
		Pane( "downtown.recess338", -160f, 916f, 107f, 90f, 252f, 150f, 1f ),
		Pane( "downtown.window339", 336f, 960f, 134f, 90f, 100f, 32f, 6f ),
		Pane( "downtown.window340", 656f, 1355.96f, 72f, 0f, 52f, 140f, 1f ),
		Pane( "downtown.recess341", 656f, 1435.96f, 126f, 0f, 96f, 28f, 4.5f ),
		Pane( "downtown.window342", 336f, 896f, 262.45f, 90f, 44.69f, 57.75f, 2f ),
		Pane( "downtown.window343", 496f, 894f, 276f, 90f, 48f, 88f, 1f ),
		Pane( "downtown.window344", 336f, 896f, 406.45f, 90f, 44.69f, 57.75f, 2f ),
		Pane( "downtown.window345", 496f, 894f, 420f, 90f, 48f, 88f, 1f ),
		Pane( "downtown.window346", 336f, 1922f, 276f, 90f, 48f, 88f, 1f ),
		Pane( "downtown.window347", 496f, 1922f, 276f, 90f, 48f, 88f, 1f ),
		Pane( "downtown.window348", 336f, 1922f, 420f, 90f, 48f, 88f, 1f ),
		Pane( "downtown.window349", 496f, 1922f, 420f, 90f, 48f, 88f, 1f ),
		Pane( "downtown.window350", 1504f, 128f, 64f, 0f, 56f, 120f, 1f ),
		Pane( "downtown.window351", 1504f, -64f, 64f, 0f, 56f, 120f, 1f ),
		Pane( "downtown.recess352", -2437.17f, 1018.83f, 347.97f, 45f, 42.63f, 66.63f, 1.5f ),
		Pane( "downtown.recess353", -2982.91f, 1024.46f, 72f, 55f, 52.35f, 72f, 2.5f ),
		Pane( "downtown.recess354", -2980.42f, 1147.58f, 72f, 135f, 53.48f, 68f, 2.5f ),
		Pane( "downtown.recess355", -920.71f, -1216.5f, 80f, 125f, 10.46f, 92f, 6f ),
		Pane( "downtown.recess356", -5861.96f, 1340.49f, 72f, 130f, 10.33f, 90f, 6f ),
		Pane( "downtown.recess362", -5978.04f, 1340.49f, 72f, 50f, 10.33f, 90f, 6f ),
		Pane( "downtown.recess357", -5600.03f, 4967.97f, 138f, 135f, 62f, 36f, 1.5f ),
		Pane( "downtown.recess358", -859.54f, 964.47f, 80f, 45f, 96.01f, 95.99f, 6f ),
		Pane( "downtown.recess359", 1568f, 576f, 72f, 135f, 113.04f, 104f, 1.5f ),
		Pane( "downtown.recess360", 1651.83f, 628.35f, 72f, 105f, 83.18f, 104f, 2.5f ),
		Pane( "downtown.recess361", 1518.18f, 491.36f, 72f, 165f, 81.51f, 104f, 2.5f ),
	};

	private static DowntownOpening Pane( string id, float x, float y, float z, float yaw, float width, float height, float clearance = 1f ) =>
		new( id, new Vector3( x, y, z ), Rotation.FromYaw( yaw ),
			new Vector3( 1, width - clearance, height - clearance ), DowntownHinge.None, DowntownOpeningKind.Window );

	internal static void AppendRaisedPanes( Scene scene, List<DowntownOpening> rows )
	{
		foreach ( var pane in RaisedPanes )
		{
			var pose = new Transform( pane.Center, pane.Rotation );
			Vector3 P( float x, float y, float z ) => pose.PointToWorld( new Vector3( x, y, z ) );
			bool Edge( float y, float z )
			{
				bool Hit( float dy, float dz )
				{
					var edge = scene.Trace.Ray( P( 0, dy, dz ), P( 0, y + dy, z + dz ) ).IgnoreDynamic().WithoutTags( "trigger" ).Run();
					return edge.Hit && !edge.StartedSolid;
				}
				if ( Hit( 0, 0 ) ) return true;
				// The curved facade has interrupted lintels and sills.
				if ( pane.Id is not ("downtown.recess341" or "downtown.recess360" or "downtown.recess361") ) return false;
				var offset = pane.Size.y * .32f;
				return z != 0 && (Hit( offset, 0 ) || Hit( -offset, 0 ));
			}

			var side = pane.Size.y / 2 + 3.75f;
			var end = pane.Size.z / 2 + 3.75f;
			if ( !Edge( 0, -end ) || !Edge( 0, end ) || !Edge( side, 0 ) || !Edge( -side, 0 ) ) continue;
			// Some recessed lights have a solid backing just behind the frame.
			var depth = pane.Id.StartsWith( "downtown.recess", StringComparison.Ordinal ) ? 2 : 30;
			var through = scene.Trace.Ray( P( -depth, 0, 0 ), P( depth, 0, 0 ) ).WithoutTags( "trigger" ).Run();
			if ( through.Hit || through.StartedSolid ) continue;
			var frame = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( 3, pane.Size.y, pane.Size.z ) );
			var space = scene.Trace.Box( frame, pane.Center, pane.Center ).Rotated( pane.Rotation ).WithoutTags( "trigger" ).Run();
			if ( !space.Hit && !space.StartedSolid ) rows.Add( pane );
		}
	}

	public DowntownWindows( Scene scene ) : base( scene ) { }

	private static MapInstance LaunchMap( Scene scene )
	{
		if ( !DowntownHost.Active || !Networking.IsHost || Game.IsOnMenu || !scene.IsValid() ||
			scene.IsDestroyed || scene.IsEditor || scene.IsLoading || scene != Game.ActiveScene ) return null;

		MapInstance current = null;
		foreach ( var map in scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || map.Scene != scene || !map.Active || !map.UseMapFromLaunch ) continue;
			if ( current is not null || !map.IsLoaded ||
				!string.Equals( map.MapName, DowntownOpenings.MapId, StringComparison.Ordinal ) ) return null;
			current = map;
		}
		return current;
	}

	internal static bool TryCreate( Scene scene, DowntownOpening opening, out GameObject instance )
	{
		instance = null;
		if ( opening.Kind != DowntownOpeningKind.Window || opening.Hinge != DowntownHinge.None ||
			!DowntownOpenings.TryValidate( DowntownOpenings.All, out _ ) || (!DowntownOpenings.All.Contains( opening ) && !RaisedPanes.Contains( opening )) ) return false;

		var map = LaunchMap( scene );
		if ( map is null || Get( scene ) is not { } factory || factory.creating ) return false;

		// An unload or batch rollback destroys the returned root. Only reuse a surviving exact instance.
		if ( factory.panes.TryGetValue( opening.Id, out var prior ) )
		{
			if ( prior.Root.IsValid() && !prior.Root.IsDestroyed )
			{
				if ( !ReferenceEquals( prior.Map, map ) || prior.Opening != opening || prior.Root.Scene != scene ) return false;
				instance = prior.Root;
				return true;
			}
			factory.panes.Remove( opening.Id );
		}

		bool CurrentMap() => ReferenceEquals( LaunchMap( scene ), map ) && ReferenceEquals( Get( scene ), factory );
		factory.creating = true;
		GameObject root = null;
		try
		{
			if ( !FileSystem.Mounted.FileExists( GlassPath + "_c" ) ) return false;
			var glass = Material.Load( GlassPath );
			var cube = Model.Cube;
			if ( glass is not { IsError: false } || cube is not { IsError: false } || !CurrentMap() ) return false;

			root = scene.CreateObject( false );
			root.Name = $"Downtown window {opening.Id}";
			root.Flags |= GameObjectFlags.NotSaved;
			root.WorldPosition = opening.Center;
			root.WorldRotation = opening.Rotation;

			// Core models/dev/box.vmdl is centered and 50 units per side. Scale both components once.
			// A thin pane: the frame (DowntownWindowSash) hides its edges in a rebate.
			const float side = 50f;
			root.WorldScale = new Vector3( GlassThickness, opening.Size.y, opening.Size.z ) / side;
			var renderer = root.AddComponent<ModelRenderer>();
			renderer.Model = cube;
			renderer.MaterialOverride = glass;
#if SANDBOX
			root.AddComponent<DowntownWindowSash>().PaneSize = opening.Size;
#endif
			renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
			var collider = root.AddComponent<BoxCollider>();
			collider.Center = Vector3.Zero;
			collider.Scale = new Vector3( side, side, side );

			if ( !CurrentMap() || !root.NetworkSpawn( true, null ) || !CurrentMap() ||
				!root.IsValid() || root.IsDestroyed || root.Scene != scene || !renderer.Active || !collider.Active ) return false;

			factory.panes.Add( opening.Id, (map, opening, root) );
			instance = root;
			return true;
		}
		finally
		{
			factory.creating = false;
			if ( instance is null && root.IsValid() && !root.IsDestroyed ) root.Destroy();
		}
	}
}

#if SANDBOX
/// <summary>
/// The visible window around one pane: a frame fitted to the measured opening (jambs, head, a deeper sill member),
/// a sill and stool on the wall faces where the wall is found, and mullions only on wide openings. Client-only
/// presentation; the pane's own glass and box collider on the root own all collision.
/// </summary>
internal sealed class DowntownWindowSash : Component
{
	[Sync] internal Vector3 PaneSize { get; set; }
#if !SERVER
	// Assets v2 supplies a tintable painted frame; Sandbox's steel (vertex tint shader) stands in until it lands.
	private static readonly string[] FrameMaterials = { "materials/drn/window/frame.vmat", "materials/construction/steel/steel.vmat" };
	private static readonly Color32 Paint = new( 58, 60, 62 );
	private const float UvScale = 1f / 48f;
	// Never let a face sit exactly on map geometry.
	private const float Shy = .05f;
	private static Material frameMaterial;
	private static bool materialTried;
	private bool built;

	protected override void OnUpdate()
	{
		base.OnUpdate();
		var size = PaneSize;
		if ( built || !size.IsFinite || size.y < 4 || size.z < 8 || !Scene.IsValid() ) return;
		built = true;
		var fit = Measure( size );
		// Glass first, so a missing frame material never leaves the stock black pane (Shaders R2, 9f3aa709).
		var shallow = fit.Depth < ShallowVoid;
		var pane = shallow ? Load( SmokedMaterials, ref smokedMaterial, ref smokedTried ) : Load( ClearMaterials, ref clearMaterial, ref clearTried );
		if ( pane is not null && GetComponent<ModelRenderer>() is { } renderer ) renderer.MaterialOverride = pane;
		if ( LoadFrameMaterial() is not { } material ) return;
		var style = StyleOf( size );
		// Stable per pane on every client (no runtime-randomised hashing).
		var p = WorldPosition;
		var seed = (int)(MathF.Abs( p.x * 7.13f + p.y * 3.71f + p.z * 1.37f ) % 9973f);
		Attach( "Window frame", Frame( material, size, fit, style ) );

		// Every pane gets project glass (Shaders' drn_glass through Assets' vmats): the engine's own glass shader
		// can't compile in a project, which is why stock glass rendered flat black. A shallow void behind the pane
		// (sealed upper floors) gets the lit interior card just inside the reveal, so the glass shows a room, not a
		// hole. Sash windows (with a room or a card behind) get blinds or curtains about two times in three.
		if ( shallow && Load( InteriorMaterials, ref interiorMaterial, ref interiorTried ) is { } room )
			Attach( "Window interior", Card( room, fit ) );
		Attach( "Window dressing", Dressing( material, size, fit, style, seed ) );
	}

	private const float ShallowVoid = 64f;
	// Assets' window glass (6d66ad4): clear where a room is behind, smoked (reflection dominant) over a card, and the
	// opaque reflective glass as the fallback while drn_glass is unavailable, so a pane never shows the void.
	private static readonly string[] ClearMaterials = { "materials/drn/window/glass_clear.vmat", "materials/drn/window/glass.vmat" };
	private static readonly string[] SmokedMaterials = { "materials/drn/window/glass_smoked.vmat", "materials/drn/window/glass.vmat" };
	private static readonly string[] InteriorMaterials = { "materials/drn/window/interior.vmat" };

	/// <summary>One quad across the reveal, facing the street, a little behind the dressing and never past the
	/// measured free space. UVs run 0..1 across the pane (interior.vmat's glow is centred and does not tile).</summary>
	private static Model Card( Material material, Fit fit )
	{
		var s = fit.Inside;
		var x = s * MathF.Max( 4.6f, MathF.Min( fit.Depth - .4f, 10f ) );
		var y0 = -fit.Left - 1f; var y1 = fit.Right + 1f;
		var z0 = -fit.Bottom - 1f; var z1 = fit.Top + 1f;
		var normal = new Vector3( -s, 0, 0 );
		var tangent = s > 0 ? Vector3.Left : Vector3.Right;
		Vertex V( float y, float z ) => new( new Vector3( x, y, z ), normal, tangent,
			new Vector4( s > 0 ? (y1 - y) / (y1 - y0) : (y - y0) / (y1 - y0), (z1 - z) / (z1 - z0), 0, 0 ) ) { Color = Color32.White };
		var vertices = new List<Vertex> { V( y0, z0 ), V( y1, z0 ), V( y1, z1 ), V( y0, z1 ) };
		// Wind toward the street side (-s along X).
		var indices = s > 0 ? new List<int> { 0, 2, 1, 0, 3, 2 } : new List<int> { 0, 1, 2, 0, 2, 3 };
		return Build( material, vertices, indices, $"downtown/window_interior_{fit.Left + fit.Right:0.#}x{fit.Top + fit.Bottom:0.#}" );
	}
	private static Material clearMaterial, smokedMaterial, interiorMaterial;
	private static bool clearTried, smokedTried, interiorTried;

	private void Attach( string name, Model model )
	{
		if ( model is null ) return;
		var child = new GameObject( GameObject, true, name );
		child.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		// Cancel the parent's pane scale. The frame is in map units.
		var scale = WorldScale;
		child.LocalTransform = new global::Transform( Vector3.Zero, Rotation.Identity,
			new Vector3( 1f / scale.x, 1f / scale.y, 1f / scale.z ) );
		child.AddComponent<ModelRenderer>().Model = model;
	}

	/// <summary>Sash: a tall, narrow window (double-hung, with a meeting rail and glazing bars). Shopfront: wide or
	/// squat glazing (mullions and, when tall, a transom bar; no glazing bars).</summary>
	private enum Style { Sash, Shopfront }

	private static Style StyleOf( Vector3 size ) => size.y <= 100f && size.z >= size.y * 1.1f ? Style.Sash : Style.Shopfront;

	private static Material LoadFrameMaterial() => Load( FrameMaterials, ref frameMaterial, ref materialTried );

	// The first of the paths that exists and loads, cached; null when none does.
	private static Material Load( string[] paths, ref Material cache, ref bool tried )
	{
		if ( tried ) return cache;
		tried = true;
		foreach ( var path in paths )
		{
			try
			{
				if ( !FileSystem.Mounted.FileExists( path + "_c" ) && !FileSystem.Mounted.FileExists( path ) ) continue;
				var candidate = Sandbox.Material.Load( path );
				if ( candidate is { IsError: false } ) return cache = candidate;
			}
			catch ( Exception ) { }
		}
		return null;
	}

	/// <summary>The opening's edges and the wall faces, measured from the map around this pane (local units).</summary>
	/// <summary>Inside is +1 or -1 along local X: the side with less free space (the street side is open).
	/// Depth is the free distance from the glass into that side (1500 when nothing is found).</summary>
	private readonly record struct Fit( float Left, float Right, float Bottom, float Top, float Back, float Front, bool BackWall, bool FrontWall,
		float Inside, float Depth );

	private Fit Measure( Vector3 size )
	{
		var pose = new global::Transform( WorldPosition, WorldRotation );
		Vector3 P( float x, float y, float z ) => pose.PointToWorld( new Vector3( x, y, z ) );
		float? Hit( Vector3 from, Vector3 to )
		{
			var tr = Scene.Trace.Ray( from, to ).IgnoreGameObjectHierarchy( GameObject ).IgnoreDynamic().WithoutTags( "trigger" ).Run();
			return tr.Hit && !tr.StartedSolid ? tr.Distance : null;
		}

		// Reveal edges in the glass plane. The surveyed pane sits a little inside each edge.
		float Edge( float half, Vector3 axis, float reach )
		{
			var found = Hit( P( 0, 0, 0 ), pose.PointToWorld( axis * (half + reach) ) );
			return found is float d && d >= half - .5f ? d : half + .5f;
		}
		var right = Edge( size.y / 2, Vector3.Left, 6 );
		var left = Edge( size.y / 2, Vector3.Right, 6 );
		var top = Edge( size.z / 2, Vector3.Up, 6 );
		var bottom = Edge( size.z / 2, Vector3.Down, 6 );

		// Wall faces just outside the opening, either side of the glass. Also any backing inside a recess.
		float? Face( float x )
		{
			// The face nearest the glass on this side bounds the frame.
			float? nearest = null;
			foreach ( var (y, z) in new[] { (right + 1.5f, 0f), (-left - 1.5f, 0f), (0f, -bottom - 1.5f) } )
			{
				if ( Hit( P( x, y, z ), P( 0, y, z ) ) is not float d ) continue;
				var at = x - MathF.Sign( x ) * d;
				if ( nearest is null || MathF.Abs( at ) < MathF.Abs( nearest.Value ) ) nearest = at;
			}
			return nearest;
		}
		var front = Face( 24 );
		var back = Face( -24 );
		var frontWall = front is float f && f > .3f;
		var backWall = back is float b && b < -.3f;
		var frontLimit = frontWall ? front.Value : 2.5f;
		var backLimit = backWall ? back.Value : -2.5f;
		if ( Hit( P( 0, 0, 0 ), P( 3, 0, 0 ) ) is float ahead ) frontLimit = MathF.Min( frontLimit, ahead );
		if ( Hit( P( 0, 0, 0 ), P( -3, 0, 0 ) ) is float behind ) backLimit = MathF.Max( backLimit, -behind );
		// Free space either side of the glass, averaged over three points across the pane.
		float Free( float dir )
		{
			var sum = 0f;
			foreach ( var y in new[] { 0f, size.y * .3f, -size.y * .3f } )
				sum += Hit( P( 0, y, 0 ), P( dir * 1500, y, 0 ) ) ?? 1500;
			return sum / 3;
		}
		var freeFront = Free( 1 );
		var freeBack = Free( -1 );
		var inside = freeBack <= freeFront ? -1f : 1f;
		return new Fit( left, right, bottom, top, backLimit, frontLimit, backWall, frontWall, inside, MathF.Min( freeBack, freeFront ) );
	}

	private static Model Frame( Material material, Vector3 size, Fit fit, Style style )
	{
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		void Block( float ax, float bx, float ay, float by, float az, float bz )
		{
			if ( bx - ax < .05f || by - ay < .05f || bz - az < .05f ) return;
			AddBox( vertices, indices, new Vector3( ax, ay, az ), new Vector3( bx, by, bz ) );
		}

		// Frame face width: proportional, never thinner than the glass rebate it must hide.
		var face = Math.Clamp( MathF.Min( fit.Left + fit.Right, fit.Top + fit.Bottom ) * .06f, 1.4f, 3f );
		float Member( float edge, float glassHalf ) => MathF.Max( face, edge - glassHalf + .6f );
		var jambL = Member( fit.Left, size.y / 2 );
		var jambR = Member( fit.Right, size.y / 2 );
		var head = Member( fit.Top, size.z / 2 );
		var sill = Member( fit.Bottom, size.z / 2 ) * 1.35f;

		// Depth: centred on the glass, up to 5 deep, stopping short of the wall faces (flush on thin walls).
		var x0 = MathF.Max( fit.Back + Shy, -2.5f );
		var x1 = MathF.Min( fit.Front - Shy, 2.5f );
		if ( x1 - x0 < GlassDepth ) { x0 = -GlassDepth / 2; x1 = GlassDepth / 2; }
		var yL = -fit.Left + Shy;
		var yR = fit.Right - Shy;
		var zB = -fit.Bottom + Shy;
		var zT = fit.Top - Shy;

		Block( x0, x1, yL, yL + jambL, zB, zT );
		Block( x0, x1, yR - jambR, yR, zB, zT );
		Block( x0, x1, yL + jambL, yR - jambR, zT - head, zT );
		Block( x0, x1, yL + jambL, yR - jambR, zB, zB + sill );

		// Glass stops: a slim bead on each face of the pane, inside the frame.
		const float bead = .55f;
		var g = DowntownWindows.GlassThickness / 2;
		foreach ( var side in new[] { -1f, 1f } )
		{
			float a = side < 0 ? MathF.Max( x0, -g - .6f ) : g, b = side < 0 ? -g : MathF.Min( x1, g + .6f );
			Block( a, b, yL + jambL, yL + jambL + bead, zB + sill, zT - head );
			Block( a, b, yR - jambR - bead, yR - jambR, zB + sill, zT - head );
			Block( a, b, yL + jambL, yR - jambR, zT - head - bead, zT - head );
			Block( a, b, yL + jambL, yR - jambR, zB + sill, zB + sill + bead );
		}

		var clear = yR - jambR - (yL + jambL);
		var y0 = yL + jambL;
		var lowZ = zB + sill;
		var highZ = zT - head;
		var height = highZ - lowZ;
		// Glazing bars sit on both faces of the glass, like the stops, so the pane reads as divided lights.
		void Bar( float ay, float by, float az, float bz )
		{
			foreach ( var s in new[] { -1f, 1f } )
				Block( s < 0 ? MathF.Max( x0, -g - .7f ) : g, s < 0 ? -g : MathF.Min( x1, g + .7f ), ay, by, az, bz );
		}

		if ( style == Style.Sash )
		{
			// Double-hung: a meeting rail across the middle, then each sash divided into two by two lights
			// (one column on narrow windows, one row on short sashes).
			var rail = face * 1.1f;
			var mid = lowZ + height * .5f;
			Block( x0 + .15f, x1 - .15f, y0, y0 + clear, mid - rail / 2, mid + rail / 2 );
			var bar = MathF.Max( .7f, face * .45f );
			var columns = clear > 36f ? 2 : 1;
			var rows = height * .5f > 34f ? 2 : 1;
			for ( var c = 1; c < columns; c++ )
			{
				var y = y0 + clear * c / columns;
				Bar( y - bar / 2, y + bar / 2, lowZ, highZ );
			}
			foreach ( var (a, b) in new[] { (lowZ, mid - rail / 2), (mid + rail / 2, highZ) } )
				for ( var r = 1; r < rows; r++ )
				{
					var z = a + (b - a) * r / rows;
					Bar( y0, y0 + clear, z - bar / 2, z + bar / 2 );
				}
		}
		else
		{
			// Shopfront: mullions so no light is wider than about 90 units, and a transom bar on tall glazing.
			var lights = (int)MathF.Ceiling( clear / 90f );
			var mullion = face * .8f;
			for ( var i = 1; i < lights; i++ )
			{
				var y = y0 + clear * i / lights;
				Block( x0 + .2f, x1 - .2f, y - mullion / 2, y + mullion / 2, lowZ, highZ );
			}
			if ( height > 100f )
			{
				var z = highZ - MathF.Min( 30f, height * .25f );
				Block( x0 + .2f, x1 - .2f, y0, y0 + clear, z - mullion / 2, z + mullion / 2 );
			}
		}

		// Sill (and the matching stool on the other face) where a wall face was found below the opening.
		const float lip = 1.25f, drop = 1.6f, ear = 1.5f;
		if ( fit.FrontWall && fit.Front < 6 ) Block( fit.Front, fit.Front + lip, yL - ear, yR + ear, zB - drop, zB + .4f );
		if ( fit.BackWall && fit.Back > -6 ) Block( fit.Back - lip, fit.Back, yL - ear, yR + ear, zB - drop, zB + .4f );
		for ( var i = 0; i < vertices.Count; i++ )
		{
			var v = vertices[i];
			v.Color = Paint;
			vertices[i] = v;
		}
		return Build( material, vertices, indices, $"downtown/window_{size.y:0.##}x{size.z:0.##}_{style}" );
	}

	private static Model Build( Material material, List<Vertex> vertices, List<int> indices, string name )
	{
		if ( vertices.Count == 0 ) return null;
		var low = vertices[0].Position;
		var high = low;
		foreach ( var v in vertices )
		{
			low = new Vector3( MathF.Min( low.x, v.Position.x ), MathF.Min( low.y, v.Position.y ), MathF.Min( low.z, v.Position.z ) );
			high = new Vector3( MathF.Max( high.x, v.Position.x ), MathF.Max( high.y, v.Position.y ), MathF.Max( high.z, v.Position.z ) );
		}
		var bounds = new BBox( low, high );
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		return Model.Builder.AddMesh( mesh ).WithViewBounds( bounds ).WithSurface( "metal" )
			.WithName( name ).Create();
	}

	// Window dressing colours (vertex tint on the near-white frame material).
	private static readonly Color32[] BlindColors = { new( 224, 218, 204 ), new( 196, 186, 166 ), new( 150, 112, 74 ), new( 214, 214, 210 ) };
	private static readonly Color32[] CurtainColors = { new( 112, 34, 32 ), new( 88, 92, 58 ), new( 44, 56, 86 ), new( 204, 192, 160 ), new( 120, 92, 60 ) };

	/// <summary>
	/// Blinds or curtains just inside the see-through glass of a sash window with a real room behind it, about two
	/// times in three, drawn to between 35% and 80%. Shopfronts stay clear. Panes over a shallow void get the
	/// opaque glass or interior card instead (OnUpdate), so nothing behind them would show.
	/// </summary>
	private static Model Dressing( Material material, Vector3 size, Fit fit, Style style, int seed )
	{
		if ( style == Style.Shopfront || seed % 3 == 0 ) return null;

		var vertices = new List<Vertex>();
		var indices = new List<int>();
		void Block( Color32 color, float ax, float bx, float ay, float by, float az, float bz )
		{
			if ( bx - ax < .05f || by - ay < .05f || bz - az < .05f ) return;
			var start = vertices.Count;
			AddBox( vertices, indices, new Vector3( ax, ay, az ), new Vector3( bx, by, bz ) );
			for ( var i = start; i < vertices.Count; i++ )
			{
				var v = vertices[i];
				v.Color = color;
				vertices[i] = v;
			}
		}

		var s = fit.Inside;
		// Just inside the frame, clear of the glass, never past the measured free space.
		var near = MathF.Min( 3.2f, MathF.Max( 1.2f, fit.Depth - 1.5f ) );
		var y0 = -fit.Left + .3f;
		var y1 = fit.Right - .3f;
		var z0 = -fit.Bottom + .3f;
		var z1 = fit.Top - .3f;
		var height = z1 - z0;
		// x interval on the inside, from a (nearer the glass) to b (deeper).
		void Layer( Color32 color, float from, float thick, float ay, float by, float az, float bz )
		{
			var a = from;
			var b = from + thick;
			if ( s > 0 ) Block( color, a, b, ay, by, az, bz );
			else Block( color, -b, -a, ay, by, az, bz );
		}

		var cover = .35f + (seed % 10) * .05f;
		if ( (seed / 3) % 2 == 0 )
		{
			// Venetian blind: slats from the head down to the cover line, a bottom rail, a head box.
			var color = BlindColors[(seed / 7) % BlindColors.Length];
			var bottom = z1 - height * cover;
			Layer( color, near, 1.6f, y0, y1, z1 - 2.2f, z1 );
			for ( var z = z1 - 2.2f - 2.8f; z > bottom; z -= 2.8f )
				Layer( color, near + .4f, .9f, y0 + .4f, y1 - .4f, z, z + 2.1f );
			Layer( color, near + .2f, 1.2f, y0 + .2f, y1 - .2f, bottom - 1.2f, bottom );
		}
		else
		{
			// Curtains: two pleated panels from a rod, each covering half the width times the cover.
			var color = CurtainColors[(seed / 7) % CurtainColors.Length];
			var rod = new Color32( 70, 62, 54 );
			Layer( rod, near + 1.2f, .7f, y0 - 1.5f, y1 + 1.5f, z1 - .8f, z1 );
			var width = (y1 - y0) * .5f * cover;
			foreach ( var (from, dir) in new[] { (y0, 1f), (y1, -1f) } )
			{
				const float pleat = 3.2f;
				var count = Math.Max( 2, (int)MathF.Ceiling( width / pleat ) );
				for ( var i = 0; i < count; i++ )
				{
					var a = from + dir * i * pleat;
					var b = from + dir * MathF.Min( (i + 1) * pleat, width );
					// Alternate depth so the folds catch the light.
					Layer( color, near + (i % 2 == 0 ? .3f : 1.1f), .7f, MathF.Min( a, b ), MathF.Max( a, b ), z0 + .6f, z1 - .9f );
				}
			}
		}
		return Build( material, vertices, indices, $"downtown/window_dressing_{size.y:0.##}x{size.z:0.##}_{seed % 30}" );
	}

	private const float GlassDepth = 1.2f;

	// A box with world-scale planar UVs so a tiling material keeps its scale on every member.
	private static void AddBox( List<Vertex> vertices, List<int> indices, Vector3 min, Vector3 max )
	{
		void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector3 u, Vector3 v )
		{
			var start = vertices.Count;
			foreach ( var p in new[] { a, b, c, d } )
				vertices.Add( new Vertex( p, normal, u, new Vector4( Vector3.Dot( p, u ) * UvScale, Vector3.Dot( p, v ) * UvScale, 0, 0 ) ) );
			indices.Add( start );
			indices.Add( start + 1 );
			indices.Add( start + 2 );
			indices.Add( start );
			indices.Add( start + 2 );
			indices.Add( start + 3 );
		}
		Vector3 C( bool x, bool y, bool z ) => new( x ? max.x : min.x, y ? max.y : min.y, z ? max.z : min.z );
		// Same winding as DowntownDoorPresentation.AddBox.
		Quad( C( true, false, false ), C( true, true, false ), C( true, true, true ), C( true, false, true ), Vector3.Forward, Vector3.Left, Vector3.Up );
		Quad( C( false, true, false ), C( false, false, false ), C( false, false, true ), C( false, true, true ), Vector3.Backward, Vector3.Right, Vector3.Up );
		Quad( C( false, true, false ), C( false, true, true ), C( true, true, true ), C( true, true, false ), Vector3.Left, Vector3.Up, Vector3.Forward );
		Quad( C( true, false, false ), C( true, false, true ), C( false, false, true ), C( false, false, false ), Vector3.Right, Vector3.Up, Vector3.Forward );
		Quad( C( false, false, true ), C( true, false, true ), C( true, true, true ), C( false, true, true ), Vector3.Up, Vector3.Forward, Vector3.Left );
		Quad( C( false, true, false ), C( true, true, false ), C( true, false, false ), C( false, false, false ), Vector3.Down, Vector3.Forward, Vector3.Left );
	}
#endif
}
#endif
