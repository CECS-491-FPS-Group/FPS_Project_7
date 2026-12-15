using UnityEngine;

[CreateAssetMenu()]
/// <summary>Legacy height-banded texture layers. Converted on the fly into a <see cref="TerrainSurfaceSet"/> so they still drive the layered terrain shader when no climate is assigned.</summary>
public class TextureData : UpdatableData {

	public Layer[] layers;

	float savedMinHeight;
	float savedMaxHeight;
	TerrainSurfaceSet runtimeSet;

	public void ApplyToMaterial(Material material) {
		TerrainSurfaceSet set = BuildRuntimeSet ();
		// The editor preview writes to its own material; the generator's runtime terrain uses ApplyGlobal.
		set.ApplyToMaterial (material, savedMinHeight, savedMaxHeight, -1000f, false);
	}

	public void ApplyGlobal(Material material, float minHeight, float maxHeight, float seaLevel) {
		savedMinHeight = minHeight;
		savedMaxHeight = maxHeight;
		BuildRuntimeSet ().ApplyToMaterial (material, minHeight, maxHeight, seaLevel, true);
	}

	public void UpdateMeshHeights(Material material, float minHeight, float maxHeight) {
		savedMinHeight = minHeight;
		savedMaxHeight = maxHeight;

		material.SetFloat ("_MinHeight", minHeight);
		material.SetFloat ("_MaxHeight", Mathf.Max (minHeight + 0.01f, maxHeight));
	}

	/// <summary>Each legacy layer starts at its height and runs to the top; the next layer covering it reproduces the old banding.</summary>
	TerrainSurfaceSet BuildRuntimeSet() {
		if (runtimeSet == null) {
			runtimeSet = CreateInstance<TerrainSurfaceSet> ();
			runtimeSet.name = name + " (Legacy)";
			runtimeSet.hideFlags = HideFlags.DontSave;
		}

		int count = layers == null ? 0 : Mathf.Min (layers.Length, TerrainSurfaceSet.MaxLayers);
		SurfaceLayer[] converted = new SurfaceLayer[count];

		for (int i = 0; i < count; i++) {
			Layer layer = layers [i];
			float next = i + 1 < count ? layers [i + 1].startHeight : 1.01f;
			converted [i] = new SurfaceLayer {
				name = "Legacy " + i,
				albedo = layer.texture,
				tint = Color.Lerp (Color.white, layer.tint, layer.tintStrength),
				tileSize = Mathf.Max (0.5f, layer.textureScale),
				heightStart = layer.startHeight,
				heightEnd = Mathf.Max (layer.startHeight, next),
				heightBlend = Mathf.Max (0.01f, layer.blendStrength * 0.5f),
				noiseBreakup = 0f,
				smoothness = 0.1f
			};
		}

		runtimeSet.layers = converted;
		runtimeSet.roadLayer = Mathf.Min (2, count - 1);
		runtimeSet.ReleaseArrays ();
		return runtimeSet;
	}

	[System.Serializable]
	public class Layer {
		public Texture2D texture;
		public Color tint;
		[Range(0,1)]
		public float tintStrength;
		[Range(0,1)]
		public float startHeight;
		[Range(0,1)]
		public float blendStrength;
		public float textureScale;
	}
}
