using System;
using UnityEditor;
using UnityEngine;

// One phase of a party (a cutscene or holiday step with its own date asset), starting on day N of the party.
[Serializable]
public class PhaseEntry
{
	public int id;
	public string name;
	public string label;
	public int defaultDay;
}

// A party the server can schedule. id and name are its ScheduledEventDate asset (date_<id>_<name>); packs are the
// content packs it needs on the live release. Field names are the parties.json fields the server reads.
[Serializable]
public class PartyEntry
{
	public int id;
	public string name;
	public string displayName;
	public string kind;
	public bool inRotation = true;
	public PhaseEntry[] phases = new PhaseEntry[0];
	public string[] packs = new string[0];
	public string defaultStart;
	public string defaultEnd;
}

// The list of parties, edited here and shipped as parties.json with each base and content update.
public class PartyCatalog : ScriptableObject
{
	public const string AssetPath = "Assets/Editor/Iceberg/PartyCatalog.asset";

	public PartyEntry[] parties = new PartyEntry[0];

	public static PartyCatalog Load()
	{
		return AssetDatabase.LoadAssetAtPath<PartyCatalog>(AssetPath);
	}
}

// The starting catalog, from the Boot scene's annual events plus Holiday and Halloween 2017, which the server runs by phases.
// Real windows from Disney's ServerData (Holiday 2017 Nov 30 to Jan 3, Halloween 2017 Oct 18 to Nov 1). Phase days for Halloween 2017 are guesses (1, 8, 15); set the real ones in the panel.
// Holiday (0) is the original 2017 party and the default Holiday: its Town, Beach and Boardwalk content gates on date 2017 (the id of date asset 0),
// which has to be open for every phase, so it starts with Construction (phase 35, day 1 = Nov 30). Holiday Party 2026 (45) is out of rotation.
public static class PartyCatalogSeed
{
	private static PhaseEntry Ph(int id, string name, string label, int day)
	{
		return new PhaseEntry { id = id, name = name, label = label, defaultDay = day };
	}

	private static PartyEntry P(int id, string name, string display, string kind, bool rotation, string start, string end, string[] packs, params PhaseEntry[] phases)
	{
		return new PartyEntry { id = id, name = name, displayName = display, kind = kind, inRotation = rotation, defaultStart = start, defaultEnd = end, packs = packs, phases = phases };
	}

	public static PartyEntry[] Entries()
	{
		string[] none = new string[0];
		string[] halloween = { "pack:event-halloween", "pack:music-halloween-events", "pack:music-halloween-songs", "pack:music-halloween-town", "pack:music-halloween-boardwalk", "pack:music-halloween-mtblizzard", "pack:music-halloween-diving" };
		string[] holiday = { "pack:event-holiday", "pack:music-holiday2017", "pack:music-party-shared", "pack:event-shared" };
		return new[]
		{
			P(0, "holidayevent", "Holiday", "main", true, "11-30", "01-03", holiday,
				Ph(35, "holidayconstruction", "Construction (Nov 30)", 1), Ph(36, "holidaydecember6", "December 6", 7), Ph(37, "holidaydecember9", "December 9", 10), Ph(38, "holidaydecember12", "December 12", 13), Ph(39, "holidaydecember19", "December 19", 20)),
			P(1, "colorevent2018", "Color Event 2018", "main", true, "01-10", "02-01", new[] { "pack:event-color", "pack:music-color2018" }),
			P(12, "aprilfools", "April Fools", "main", true, "04-01", "04-08", new[] { "pack:event-aprilfools", "pack:event-easter2018" }),
			P(13, "1stanniversary", "1st Anniversary", "main", true, "03-08", "04-01", new[] { "pack:event-anniversary", "pack:music-party-shared" }),
			P(17, "worldpenguinday", "World Penguin Day", "main", true, "04-08", "05-01", new[] { "pack:event-worldpenguinday", "pack:music-worldpenguinday2018" }),
			P(18, "pirateparty2018", "Pirate Party 2018", "main", true, "06-06", "06-27", new[] { "pack:event-pirateparty2018", "pack:music-pirate2018" }),
			P(20, "summerparty2018", "Summer Party 2018", "main", true, "07-04", "08-09", new[] { "pack:event-summerbeach2018", "pack:music-summersplash2018" }),
			P(21, "medievalparty2018", "Medieval Party 2018", "main", true, "08-15", "09-06", new[] { "pack:event-medievalparty2018", "pack:music-medieval2018", "pack:event-medievalparty2026", "pack:music-medieval2026" }),
			P(22, "halloween2018", "Halloween 2018", "main", true, "10-01", "10-24", halloween),
			P(23, "waddleon", "Waddle On", "side", false, "08-15", "09-06", new[] { "pack:event-sunset" }),
			P(27, "rdma", "RDMA", "side", true, "04-08", "05-01", new[] { "pack:event-worldpenguinday", "pack:music-worldpenguinday2018" }),
			P(29, "worldpenguinday2017", "World Penguin Day 2017", "side", true, "04-08", "04-19", new[] { "pack:event-worldpenguinday", "pack:music-worldpenguinday2018" }),
			P(30, "blizzardbeach", "Blizzard Beach", "main", true, "02-01", "03-01", new[] { "pack:event-blizzardbeach" }),
			P(34, "halloween2017", "Halloween 2017", "main", false, "10-18", "11-01", new[] { "pack:event-halloween", "pack:music-halloween-events" },
				Ph(51, "halloween2017cutscene1", "Cutscene 1", 1), Ph(52, "halloween2017cutscene2", "Cutscene 2", 8), Ph(53, "halloween2017cutscene3", "Cutscene 3", 15)),
			P(40, "opencpi1stanniversary", "OpenCPI 1st Anniversary", "main", true, "05-01", "05-09", new[] { "pack:event-anniversary", "pack:music-party-shared", "pack:event-theundertheseadiner" }),
			P(41, "20thanniversary", "20th Anniversary", "main", true, "11-02", "11-07", halloween),
			P(43, "waddleon2026", "Waddle On 2026", "main", false, "08-15", "09-06", new[] { "pack:event-sunset" }),
			P(44, "halloween2025leadup", "Halloween Lead-up", "main", true, "09-24", "10-01", new[] { "pack:event-halloween", "pack:music-halloween-events" }),
			P(45, "holidayparty2026", "Holiday Party 2026", "main", false, "12-01", "01-04", new[] { "pack:event-holiday", "pack:music-holiday-town", "pack:music-holiday-boardwalk", "pack:music-party-shared", "pack:event-frozenpartytakeover", "pack:event-shared" }),
			P(46, "summersplashleadup", "Summer Splash Lead-up", "main", true, "06-27", "07-04", new[] { "pack:event-summerbeach2018", "pack:music-summersplash2018" }),
			P(47, "halloween2026", "Halloween 2026", "main", true, "10-24", "11-02", halloween),
			P(48, "wpd2017week2", "World Penguin Day 2017, Week 2", "side", true, "04-19", "05-01", new[] { "pack:event-worldpenguinday", "pack:music-worldpenguinday2018" }),
			P(50, "mtblizzardgrandopening", "Mt. Blizzard Grand Opening", "side", false, "08-15", "09-06", new[] { "pack:event-mtblizzardgrandopening" }),
			P(54, "minifireworks", "Mini Fireworks", "side", true, "07-03", "07-06", new[] { "pack:event-minifireworks" }),
			P(55, "carworld", "Car World", "side", false, "07-03", "07-06", new[] { "pack:event-carworld" }),
		};
	}

	[MenuItem("Iceberg/Reset Party Catalog to Seed")]
	public static void Reset()
	{
		PartyCatalog catalog = PartyCatalog.Load();
		if (catalog == null)
		{
			catalog = ScriptableObject.CreateInstance<PartyCatalog>();
			AssetDatabase.CreateAsset(catalog, PartyCatalog.AssetPath);
		}
		catalog.parties = Entries();
		EditorUtility.SetDirty(catalog);
		AssetDatabase.SaveAssets();
	}
}
