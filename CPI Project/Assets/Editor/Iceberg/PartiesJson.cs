using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor.AddressableAssets;
using UnityEngine;

// parties.json: the party catalog the server reads from a base or content update (<Platform>/parties.json). The refusals
// here match the server's parse rules (web-api services/partyCatalog.ts), so a catalog the server would drop is stopped at ship.
public static class PartiesJson
{
	private static readonly Regex name = new Regex("^[a-z0-9]+$");
	private static readonly Regex packLabel = new Regex("^pack:[a-z0-9][a-z0-9-]{0,39}$");
	private static readonly Regex contentVersionPattern = new Regex("^[0-9a-f]{40}$");
	private static readonly int[] daysInMonth = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };

	private static bool MonthDay(string text)
	{
		int month, day;
		if (text == null || text.Length != 5 || text[2] != '-' || !int.TryParse(text.Substring(0, 2), out month) || !int.TryParse(text.Substring(3, 2), out day))
		{
			return false;
		}
		return month >= 1 && month <= 12 && day >= 1 && day <= daysInMonth[month - 1];
	}

	// Every reason the catalog can't ship; empty means fine. dateAssetExists(id, name) says whether the ScheduledEventDate asset is in the project.
	public static List<string> Validate(PartyCatalog c, ISet<string> packLabels, Func<int, string, bool> dateAssetExists)
	{
		List<string> errors = new List<string>();
		if (c == null || c.parties == null)
		{
			errors.Add("Party catalog: there is no catalog asset (" + PartyCatalog.AssetPath + ").");
			return errors;
		}
		HashSet<int> ids = new HashSet<int>();
		HashSet<string> names = new HashSet<string>();
		foreach (PartyEntry p in c.parties)
		{
			if (p == null)
			{
				errors.Add("Party catalog: an entry is empty.");
				continue;
			}
			string who = "Party " + p.id + " " + p.name + ": ";
			if (p.id < 0) errors.Add(who + "bad id");
			if (p.name == null || !name.IsMatch(p.name)) errors.Add(who + "name must be lowercase letters and digits");
			if (string.IsNullOrWhiteSpace(p.displayName) || p.displayName.Length > 60) errors.Add(who + "bad display name");
			if (p.kind != "main" && p.kind != "side") errors.Add(who + "kind must be main or side");
			if (!MonthDay(p.defaultStart)) errors.Add(who + "bad start date " + p.defaultStart);
			if (!MonthDay(p.defaultEnd)) errors.Add(who + "bad end date " + p.defaultEnd);
			foreach (string pack in p.packs ?? new string[0])
			{
				if (pack == null || !packLabel.IsMatch(pack)) errors.Add(who + "bad pack label " + pack);
				else if (!packLabels.Contains(pack)) errors.Add(who + "unknown pack " + pack);
			}
			if (!ids.Add(p.id)) errors.Add(who + "duplicate id");
			if (p.name != null && !names.Add(p.name)) errors.Add(who + "duplicate name");
			if (p.name != null && p.id >= 0 && !dateAssetExists(p.id, p.name)) errors.Add(who + "no date asset date_" + p.id + "_" + p.name);
			foreach (PhaseEntry ph in p.phases ?? new PhaseEntry[0])
			{
				string phaseWho = who + "phase " + (ph == null ? "?" : ph.id + " " + ph.name) + ": ";
				if (ph == null) { errors.Add(who + "a phase is empty"); continue; }
				if (ph.id < 0) errors.Add(phaseWho + "bad id");
				if (ph.name == null || !name.IsMatch(ph.name)) errors.Add(phaseWho + "name must be lowercase letters and digits");
				if (string.IsNullOrWhiteSpace(ph.label) || ph.label.Length > 60) errors.Add(phaseWho + "bad label");
				if (ph.defaultDay < 1 || ph.defaultDay > 366) errors.Add(phaseWho + "defaultDay must be 1 to 366");
				if (!ids.Add(ph.id)) errors.Add(phaseWho + "id already used");
				if (ph.name != null && !names.Add(ph.name)) errors.Add(phaseWho + "name already used");
				if (ph.name != null && ph.id >= 0 && !dateAssetExists(ph.id, ph.name)) errors.Add(phaseWho + "no date asset date_" + ph.id + "_" + ph.name);
			}
		}
		return errors;
	}

	[Serializable]
	private class File
	{
		public int version = 1;
		public string contentVersion;
		public PartyEntry[] parties;
	}

	public static string Build(string contentVersion, PartyCatalog c)
	{
		if (contentVersion == null || !contentVersionPattern.IsMatch(contentVersion))
		{
			throw new ArgumentException("contentVersion must be 40 lowercase hex characters");
		}
		return JsonUtility.ToJson(new File { contentVersion = contentVersion, parties = c.parties });
	}

	// The online groups' pack labels in this project (a group with nothing built still counts here; the build step then uses what was built).
	public static HashSet<string> ProjectPackLabels()
	{
		return new HashSet<string>(AddressableAssetSettingsDefaultObject.GetSettings(true).groups.Where(ContentProfiles.IsOnlineGroup)
			.Select(group => ContentProfiles.PackLabel(group.Name.Substring("online-".Length))));
	}

	public static bool DateAssetInProject(int id, string assetName)
	{
		return Resources.Load<ScriptableObject>("definitions/scheduledeventdates/date_" + id + "_" + assetName) != null
			|| Resources.Load<ScriptableObject>("definitions/scheduledeventdates/holiday/date_" + id + "_" + assetName) != null;
	}

	// The catalog checked against this project: what a ship refuses on before building anything.
	public static List<string> ProjectErrors()
	{
		return Validate(PartyCatalog.Load(), ProjectPackLabels(), DateAssetInProject);
	}
}
