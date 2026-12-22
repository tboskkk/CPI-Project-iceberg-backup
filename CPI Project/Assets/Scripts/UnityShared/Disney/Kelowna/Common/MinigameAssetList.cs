using System;
using System.Collections.Generic;
using UnityEngine;

namespace Disney.Kelowna.Common
{
	// Everything one classic minigame loads by path. It is the one asset the game's pack is opened with: loading it brings in
	// all it refers to, so the game can go on asking for its assets on the spot. Written by MinigameAssetLists in the editor.
	public class MinigameAssetList : ScriptableObject
	{
		[Serializable]
		public class Item
		{
			// Like a Resources path, without extension: "PuffleRescue/mg_pres_life_empty".
			public string Path;

			// The asset itself, then the sprites cut from it.
			public UnityEngine.Object[] Assets;
		}

		public List<Item> Items = new List<Item>();

		public T Find<T>(string path) where T : UnityEngine.Object
		{
			path = (path ?? "").Trim('/');
			foreach (Item item in Items)
			{
				if (!string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				foreach (UnityEngine.Object asset in item.Assets)
				{
					T match = asset as T;
					if (match != null)
					{
						return match;
					}
				}
			}
			return null;
		}

		// Like Resources.LoadAll: the asset at this path, and everything in the folder of that name.
		public List<T> FindAll<T>(string path) where T : UnityEngine.Object
		{
			path = (path ?? "").Trim('/');
			List<T> found = new List<T>();
			foreach (Item item in Items)
			{
				if (!string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase) && !item.Path.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				foreach (UnityEngine.Object asset in item.Assets)
				{
					T match = asset as T;
					if (match != null)
					{
						found.Add(match);
					}
				}
			}
			return found;
		}
	}
}
