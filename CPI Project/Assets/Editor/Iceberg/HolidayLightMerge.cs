using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ClubPenguin.Holiday;
using UnityEditor;
using UnityEngine;

// The Holiday decorations hang every light bulb and candle part in the room as an object of its own, and each one costs
// a phone a draw. This turns the ones that hang together under one parent into one object with one mesh, in the prefab
// itself. Nothing looks or behaves differently:
// - Only plain objects are merged (a mesh and nothing else), with the same material and render settings, and only while
//   no script, animation or other object refers to them.
// - A string of lights stays apart from the next one, so what is out of view is still skipped, and a string that changes
//   colour when a snowball hits its target still does: InteractiveDecorationGroup colours all its children alike, except
//   those named NonInt..., which are merged separately.
// Every point is compared with the original before anything is saved. Running it again changes nothing.
public static class HolidayLightMerge
{
	private const string HolidayFolder = "Assets/Game/World/Scenes/Events/Holiday/";

	// The 2025 party's decorations for Beach and Mt Blizzard.
	private const string TakeoverFolder = "Assets/Game/World/Scenes/Events/FrozenPartyTakeover/";

	private const string NonInteractive = "NonInt";

	private static readonly Regex mergeable = new Regex("(Round|Narrow|Circle)Light|Candle|^(Red|Blue|Green|Purple|Gold)Light", RegexOptions.IgnoreCase);

	[MenuItem("Iceberg/Merge Holiday Lights (Town)")]
	public static void MergeTown()
	{
		Debug.Log(Merge(HolidayFolder + "Holiday2025_Town_Decorations.prefab"));
	}

	// The other rooms' decorations: select the prefab in the Project window first.
	[MenuItem("Iceberg/Merge Holiday Lights (Selected Prefab)")]
	public static void MergeSelected()
	{
		Debug.Log(Merge(AssetDatabase.GetAssetPath(Selection.activeObject)));
	}

	[MenuItem("Iceberg/Merge Holiday Lights (Selected Prefab)", true)]
	public static bool CanMergeSelected()
	{
		string path = AssetDatabase.GetAssetPath(Selection.activeObject);
		return (path.StartsWith(HolidayFolder, StringComparison.Ordinal) || path.StartsWith(TakeoverFolder, StringComparison.Ordinal)) && path.EndsWith(".prefab", StringComparison.Ordinal);
	}

	public static string Merge(string prefabPath)
	{
		string meshPath = prefabPath.Replace(".prefab", "_MergedLights.asset");
		GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
		try
		{
			int before = root.GetComponentsInChildren<Renderer>(true).Length;
			HashSet<UnityEngine.Object> referenced = FindReferenced(root);
			List<List<MeshRenderer>> groups = root.GetComponentsInChildren<MeshRenderer>(true)
				.Where(r => IsPlain(r, referenced))
				.GroupBy(r => r.transform.parent.GetEntityId() + "|" + Settings(r))
				.Select(g => g.ToList()).Where(g => g.Count > 1).ToList();
			if (groups.Count == 0)
			{
				return "HOLIDAY LIGHTS nothing to merge in " + prefabPath;
			}
			Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
			int merged = 0;
			foreach (List<MeshRenderer> group in groups)
			{
				merged += group.Count;
				MergeGroup(group, meshes);
			}
			SaveMeshes(meshPath, meshes.Values);
			PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
			int after = root.GetComponentsInChildren<Renderer>(true).Length;
			return "HOLIDAY LIGHTS " + prefabPath + ": " + merged + " objects became " + groups.Count + " (" + meshes.Count
				+ " different meshes, " + meshes.Values.Sum(m => m.vertexCount) + " points). Renderers " + before + " -> " + after;
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(root);
		}
	}

	private static bool IsPlain(MeshRenderer renderer, HashSet<UnityEngine.Object> referenced)
	{
		GameObject go = renderer.gameObject;
		MeshFilter filter = go.GetComponent<MeshFilter>();
		if (!mergeable.IsMatch(go.name) || go.transform.parent == null || go.transform.childCount > 0 || filter == null || filter.sharedMesh == null
			|| filter.sharedMesh.subMeshCount != 1 || filter.sharedMesh.GetTopology(0) != MeshTopology.Triangles || go.GetComponents<Component>().Length != 3
			|| renderer.sharedMaterials.Length != 1 || renderer.sharedMaterial == null
			|| !renderer.sharedMaterial.shader.name.StartsWith("CpRemix/World/Unlit Dynamic Object", StringComparison.Ordinal)
			|| PrefabUtility.IsPartOfPrefabInstance(go))
		{
			return false;
		}
		// Another script on the parent could count or pick its children.
		return go.transform.parent.GetComponents<MonoBehaviour>().All(m => m is InteractiveDecorationGroup)
			&& !referenced.Contains(go) && !referenced.Contains(go.transform) && !referenced.Contains(renderer) && !referenced.Contains(filter);
	}

	private static string Settings(MeshRenderer r)
	{
		GameObject go = r.gameObject;
		return string.Join("|", go.name.StartsWith(NonInteractive, StringComparison.OrdinalIgnoreCase), r.sharedMaterial.GetEntityId(), go.activeSelf, r.enabled,
			go.layer, go.tag, (int)GameObjectUtility.GetStaticEditorFlags(go), r.shadowCastingMode, r.receiveShadows, r.lightProbeUsage,
			r.reflectionProbeUsage, r.renderingLayerMask, r.sortingLayerID, r.sortingOrder, r.rendererPriority);
	}

	// Everything in the prefab that a script or an animation points at.
	private static HashSet<UnityEngine.Object> FindReferenced(GameObject root)
	{
		HashSet<UnityEngine.Object> found = new HashSet<UnityEngine.Object>();
		foreach (Component component in root.GetComponentsInChildren<Component>(true))
		{
			if (component == null || component is Transform || component is MeshFilter || component is MeshRenderer)
			{
				continue;
			}
			SerializedProperty property = new SerializedObject(component).GetIterator();
			while (property.Next(true))
			{
				if (property.propertyType == SerializedPropertyType.ObjectReference && property.name != "m_GameObject" && property.objectReferenceValue != null)
				{
					found.Add(property.objectReferenceValue);
				}
			}
			if (component is Animator || component is Animation)
			{
				foreach (AnimationClip clip in AnimationUtility.GetAnimationClips(component.gameObject))
				{
					foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip).Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip)))
					{
						Transform target = component.transform.Find(binding.path);
						if (target != null)
						{
							found.Add(target.gameObject);
						}
					}
				}
			}
		}
		return found;
	}

	private struct Shape
	{
		public Vector3[] Points;

		public Vector2[] Uvs;

		public Color32[] Colors;

		public int[] Triangles;
	}

	private static Shape Read(MeshFilter filter)
	{
		using (Mesh.MeshDataArray data = MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh))
		{
			Mesh.MeshData mesh = data[0];
			int count = mesh.vertexCount;
			Shape shape = new Shape { Points = new Vector3[count], Uvs = new Vector2[count], Triangles = new int[mesh.GetSubMesh(0).indexCount] };
			using (var points = new Unity.Collections.NativeArray<Vector3>(count, Unity.Collections.Allocator.Temp))
			{
				mesh.GetVertices(points);
				points.CopyTo(shape.Points);
			}
			using (var uvs = new Unity.Collections.NativeArray<Vector2>(count, Unity.Collections.Allocator.Temp))
			{
				if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
				{
					mesh.GetUVs(0, uvs);
				}
				uvs.CopyTo(shape.Uvs);
			}
			// Without colours the shader gets white.
			shape.Colors = Enumerable.Repeat(new Color32(255, 255, 255, 255), count).ToArray();
			if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color))
			{
				using (var colors = new Unity.Collections.NativeArray<Color32>(count, Unity.Collections.Allocator.Temp))
				{
					mesh.GetColors(colors);
					colors.CopyTo(shape.Colors);
				}
			}
			using (var triangles = new Unity.Collections.NativeArray<int>(shape.Triangles.Length, Unity.Collections.Allocator.Temp))
			{
				mesh.GetIndices(triangles, 0);
				triangles.CopyTo(shape.Triangles);
			}
			return shape;
		}
	}

	private static void MergeGroup(List<MeshRenderer> group, Dictionary<string, Mesh> meshes)
	{
		Transform parent = group[0].transform.parent;
		List<Vector3> points = new List<Vector3>(), world = new List<Vector3>();
		List<Vector2> uvs = new List<Vector2>();
		List<Color32> colors = new List<Color32>();
		List<int> triangles = new List<int>();
		foreach (MeshRenderer renderer in group)
		{
			Transform t = renderer.transform;
			Shape shape = Read(renderer.GetComponent<MeshFilter>());
			Matrix4x4 toParent = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
			// A mirrored object would otherwise show its inside.
			bool mirrored = toParent.determinant < 0f;
			for (int i = 0; i < shape.Triangles.Length; i += 3)
			{
				triangles.Add(points.Count + shape.Triangles[i]);
				triangles.Add(points.Count + shape.Triangles[mirrored ? i + 2 : i + 1]);
				triangles.Add(points.Count + shape.Triangles[mirrored ? i + 1 : i + 2]);
			}
			world.AddRange(shape.Points.Select(p => t.localToWorldMatrix.MultiplyPoint3x4(p)));
			points.AddRange(shape.Points.Select(p => toParent.MultiplyPoint3x4(p)));
			uvs.AddRange(shape.Uvs);
			colors.AddRange(shape.Colors);
		}

		// The same wreath hangs in many places: it needs its mesh only once.
		string key = string.Join(";", points.Select(p => p.ToString("F4"))) + string.Join(";", uvs.Select(u => u.ToString("F5")))
			+ string.Join(";", colors.Select(c => c.ToString())) + string.Join(";", triangles);
		if (!meshes.TryGetValue(key, out Mesh mesh))
		{
			mesh = new Mesh { name = parent.name + "_Lights" + meshes.Count };
			mesh.SetVertices(points);
			mesh.SetUVs(0, uvs);
			if (colors.Any(c => c.r != 255 || c.g != 255 || c.b != 255 || c.a != 255))
			{
				mesh.SetColors(colors);
			}
			mesh.SetTriangles(triangles, 0);
			mesh.RecalculateBounds();
			meshes.Add(key, mesh);
		}

		MeshRenderer kept = group[0];
		bool nonInteractive = kept.name.StartsWith(NonInteractive, StringComparison.OrdinalIgnoreCase);
		kept.name = (nonInteractive ? NonInteractive : "") + "MergedLights";
		kept.transform.localPosition = Vector3.zero;
		kept.transform.localRotation = Quaternion.identity;
		kept.transform.localScale = Vector3.one;
		kept.GetComponent<MeshFilter>().sharedMesh = mesh;
		foreach (MeshRenderer renderer in group.Skip(1))
		{
			UnityEngine.Object.DestroyImmediate(renderer.gameObject);
		}

		Vector3[] now = mesh.vertices;
		for (int i = 0; i < now.Length; i++)
		{
			if ((kept.transform.localToWorldMatrix.MultiplyPoint3x4(now[i]) - world[i]).magnitude > 0.001f)
			{
				throw new Exception("HOLIDAY LIGHTS a point moved in " + parent.name + ", nothing was saved");
			}
		}
	}

	private static void SaveMeshes(string path, IEnumerable<Mesh> meshes)
	{
		if (AssetDatabase.LoadMainAssetAtPath(path) != null)
		{
			throw new Exception("HOLIDAY LIGHTS " + path + " exists already. Restore the prefab and delete that file to merge from the start.");
		}
		Mesh first = null;
		foreach (Mesh mesh in meshes)
		{
			// Only the graphics card needs them.
			mesh.UploadMeshData(true);
			if (first == null)
			{
				first = mesh;
				AssetDatabase.CreateAsset(mesh, path);
			}
			else
			{
				AssetDatabase.AddObjectToAsset(mesh, path);
			}
		}
		AssetDatabase.SaveAssets();
	}
}
