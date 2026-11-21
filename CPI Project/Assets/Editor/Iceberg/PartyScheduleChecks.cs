using System;
using System.Collections.Generic;
using System.Reflection;
using ClubPenguin.Net;
using UnityEngine;

// Headless checks for the dated party windows and party.refetch:
//   tools/iceberg-checks.sh PartyScheduleChecks
// Passes only when the log says "CHECKS DONE failures=0". Failures are logged as "CHECK FAILED: ...".
// The controller's helpers are internal, so they are reached by reflection.
public static class PartyScheduleChecks
{
	private static int failures;
	private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
	private static readonly Type Controller = typeof(AnnualEventsController3000);
	private static readonly Type ScheduleType = Controller.GetNestedType("ServerSchedule", Any);

	private const string HolidayPath = "definitions/scheduledeventdates/holiday/date_36_holidaydecember6";
	private const string HalloweenPath = "definitions/scheduledeventdates/date_22_halloween2018";

	private static void Check(bool ok, string what)
	{
		Debug.Log((ok ? "CHECK OK: " : "CHECK FAILED: ") + what);
		if (!ok) failures++;
	}

	private static object Call(string method, params object[] args)
	{
		MethodInfo m = Controller.GetMethod(method, Any);
		if (m == null) { Check(false, "controller has " + method); return null; }
		return m.Invoke(null, args);
	}

	private static object Parse(string json)
	{
		object[] args = { json, null };
		bool ok = (bool)Call("TryParseSchedule", args);
		return ok ? args[1] : null;
	}

	private static object Field(object o, string name)
	{
		return o.GetType().GetField(name, Any).GetValue(o);
	}

	private static string Win(int id, string name, string kind, string start, string end)
	{
		return "{\"dateId\":" + id + ",\"name\":\"" + name + "\",\"partyId\":22,\"kind\":\"" + kind + "\",\"start\":\"" + start + "\",\"end\":\"" + end + "\"}";
	}

	private static string V2(string calendar, params string[] windows)
	{
		return "{\"version\":2,\"rev\":7,\"mode\":\"auto\",\"party\":null,\"calendar\":[" + calendar + "],\"dates\":[" + string.Join(",", windows) + "]}";
	}

	private const string Cal22 = "{\"id\":22,\"name\":\"halloween2018\",\"start\":\"10-01\",\"end\":\"10-24\",\"calendar\":true}";

	// Date asset values as (day, month, year, ms) for start and end.
	private static long[] Snapshot(ScriptableObject asset)
	{
		object dates = Field(asset, "Dates");
		List<long> v = new List<long>();
		foreach (string which in new[] { "StartDate", "EndDate" })
		{
			object d = Field(dates, which);
			foreach (string f in new[] { "day", "month", "year", "TimeStampInMilliseconds" })
			{
				object x = Field(d, f);
				v.Add(Convert.ToInt64(x));
			}
		}
		return v.ToArray();
	}

	private static void Restore(ScriptableObject asset, long[] v)
	{
		object dates = Field(asset, "Dates");
		int i = 0;
		foreach (string which in new[] { "StartDate", "EndDate" })
		{
			object d = Field(dates, which);
			foreach (string f in new[] { "day", "month", "year", "TimeStampInMilliseconds" })
			{
				FieldInfo fi = d.GetType().GetField(f, Any);
				fi.SetValue(d, Convert.ChangeType(v[i++], fi.FieldType));
			}
		}
	}

	private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

	private static DateTimeOffset At(string iso)
	{
		return DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
	}

	public static void Run()
	{
		ScriptableObject holiday = null, halloween = null;
		long[] holidayBefore = null, halloweenBefore = null;
		try
		{
			Check(ScheduleType != null, "ServerSchedule type found");
			if (ScheduleType == null) return;
			holiday = Resources.Load<ScriptableObject>(HolidayPath);
			halloween = Resources.Load<ScriptableObject>(HalloweenPath);
			Check(holiday != null && halloween != null, "test date assets load (Holiday/Date_36, Date_22)");
			if (holiday == null || halloween == null) return;
			holidayBefore = Snapshot(holiday);
			halloweenBefore = Snapshot(halloween);

			object v1 = Parse("{\"version\":1,\"mode\":\"auto\",\"party\":null,\"calendar\":[" + Cal22 + "]}");
			Check(v1 != null && Field(v1, "dates") == null, "v1 still parses (no dates)");

			// The server keeps version 1 so older clients still accept the file; the dates key marks the dated format.
			object v1dates = Parse(V2(Cal22, Win(22, "halloween2018", "party", "2026-10-01T00:00:00.000Z", "2026-10-24T00:00:00.000Z")).Replace("\"version\":2", "\"version\":1"));
			Check(v1dates != null && Field(v1dates, "dates") != null, "version 1 with dates keeps the dates (dated windows)");

			string good = Win(22, "halloween2018", "party", "2026-10-01T00:00:00.000Z", "2026-10-24T00:00:00.000Z");
			string phase = Win(36, "holidaydecember6", "phase", "2026-12-06T00:00:00.000Z", "2026-12-08T00:00:00.000Z");
			object v2 = Parse(V2(Cal22, good, phase));
			object[] wargs = { v2, null };
			IList<(int, string, DateTimeOffset, DateTimeOffset)> wins = v2 == null ? null : (List<(int, string, DateTimeOffset, DateTimeOffset)>)Call("WindowsFor", wargs);
			Check(wins != null && wins.Count == 2 && wins[0].Item3 == At("2026-10-01T00:00:00Z") && wins[0].Item3.Offset == TimeSpan.Zero && wins[1].Item4 == At("2026-12-08T00:00:00Z"), "windows parsed as UTC midnights");

			object vBad = Parse(V2(Cal22, good, Win(36, "holidaydecember6", "phase", "x", "2026-12-08T00:00:00.000Z")));
			object[] bargs = { vBad, null };
			var bwins = vBad == null ? null : (List<(int, string, DateTimeOffset, DateTimeOffset)>)Call("WindowsFor", bargs);
			var dropped = (List<string>)bargs[1];
			Check(bwins != null && bwins.Count == 1 && dropped != null && dropped.Count == 1, "bad date dropped");

			// Unknown id: skipped and logged once, the other window applied.
			object vUnknown = Parse(V2(Cal22, Win(9999, "nothingatall", "phase", "2026-12-06T00:00:00.000Z", "2026-12-08T00:00:00.000Z"), phase));
			int logged = 0;
			Action<string> log = s => logged++;
			var extra = new List<KeyValuePair<int, string>>();
			var applied = new HashSet<string>();
			var missing = (List<string>)Call("ApplyDateWindows", vUnknown, Now, extra, applied, log);
			missing = (List<string>)Call("ApplyDateWindows", vUnknown, Now, extra, applied, log);
			Check(missing != null && missing.Contains("9999|nothingatall") && logged == 1, "unknown id skipped and logged once (logged=" + logged + ")");

			long[] h = Snapshot(holiday);
			long startMs = At("2026-12-06T00:00:00Z").ToUnixTimeMilliseconds();
			long endMs = At("2026-12-08T00:00:00Z").ToUnixTimeMilliseconds();
			Check(h[0] == 6 && h[1] == 12 && h[2] == 2026 && h[3] == startMs && h[4] == 8 && h[5] == 12 && h[6] == 2026 && h[7] == endMs, "holiday phase applied (Holiday/Date_36 = Dec 6 .. Dec 8 2026)");

			long[] ha = Snapshot(halloween);
			long off0 = At("2024-01-01T00:00:00Z").ToUnixTimeMilliseconds();
			long off1 = At("2024-02-01T00:00:00Z").ToUnixTimeMilliseconds();
			Check(ha[0] == 1 && ha[1] == 1 && ha[2] == 2024 && ha[3] == off0 && ha[4] == 1 && ha[5] == 2 && ha[6] == 2024 && ha[7] == off1, "others off (calendar id without a window gets 2024-01-01..2024-02-01)");

			// Earlier phases that left the horizon are switched off too.
			object vLater = Parse(V2(Cal22, good));
			Call("ApplyDateWindows", vLater, Now, extra, applied, log);
			h = Snapshot(holiday);
			Check(h[2] == 2024 && h[3] == off0, "a phase that dropped out of the schedule goes back off");

			// Refetch flag: one fetch per request, held while a fetch is in flight.
			while ((bool)Call("ShouldStartRefetch", false)) { }
			AnnualEventsController3000.RequestRefetch();
			bool whileFetching = (bool)Call("ShouldStartRefetch", true);
			bool first = (bool)Call("ShouldStartRefetch", false);
			bool second = (bool)Call("ShouldStartRefetch", false);
			Check(!whileFetching && first && !second, "refetch flag starts exactly one fetch, and waits for one in flight");
			PartyRefetchSignal.Raise();
			Check((bool)Call("ShouldStartRefetch", false), "the network layer's signal reaches the controller");
		}
		catch (Exception e)
		{
			Check(false, "check threw: " + e);
		}
		finally
		{
			if (holiday != null && holidayBefore != null) Restore(holiday, holidayBefore);
			if (halloween != null && halloweenBefore != null) Restore(halloween, halloweenBefore);
			Debug.Log("CHECKS DONE failures=" + failures);
			if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
		}
	}
}
