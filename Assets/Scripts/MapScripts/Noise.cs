using UnityEngine;

/// <summary>Chunk noise map driven by NoiseSampler, plus the serialisable noise settings.</summary>

public static class Noise {

	public enum NormalizeMode {Local, Global};

	public static float[,] GenerateNoiseMap(int mapWidth, int mapHeight, NoiseSettings settings, HeightMapContext context) {
		float[,] noiseMap = new float[mapWidth,mapHeight];

		NoiseSampler sampler = context.CreateNoiseSampler (settings);

		float maxLocalNoiseHeight = float.MinValue;
		float minLocalNoiseHeight = float.MaxValue;

		for (int y = 0; y < mapHeight; y++) {
			for (int x = 0; x < mapWidth; x++) {
				float noiseHeight = sampler.EvaluateRaw (context.IndexToWorld (x, y));

				if (noiseHeight > maxLocalNoiseHeight) {
					maxLocalNoiseHeight = noiseHeight;
				}
				if (noiseHeight < minLocalNoiseHeight) {
					minLocalNoiseHeight = noiseHeight;
				}
				noiseMap [x, y] = noiseHeight;

				if (settings.normalizeMode == NormalizeMode.Global) {
					noiseMap [x, y] = sampler.NormalizeGlobal (noiseHeight);
				}
			}
		}

		if (settings.normalizeMode == NormalizeMode.Local) {
			for (int y = 0; y < mapHeight; y++) {
				for (int x = 0; x < mapWidth; x++) {
					noiseMap [x, y] = Mathf.InverseLerp (minLocalNoiseHeight, maxLocalNoiseHeight, noiseMap [x, y]);
				}
			}
		}

		return noiseMap;
	}

}

[System.Serializable]
public class NoiseSettings {
	[Tooltip("Local normalises each chunk against its own range, which breaks continuity between chunks. Bounded worlds with roads need Global.")]
	public Noise.NormalizeMode normalizeMode = Noise.NormalizeMode.Global;

	public float scale = 50;

	public int octaves = 6;
	[Range(0,1)]
	public float persistance =.6f;
	public float lacunarity = 2;

	[Tooltip("0 is smooth rolling fBm, 1 is fully ridged: sharp crests for mountains and dunes.")]
	[Range(0,1)]
	public float ridgedness;
	[Tooltip("How far the domain warp bends sample positions, in noise units. 0 disables it.")]
	public float warpStrength;
	[Tooltip("Size of the warp field, in noise units. Larger values give broader bends.")]
	public float warpScale = 200;

	public int seed;
	public Vector2 offset;

	public void ValidateValues() {
		scale = Mathf.Max (scale, 0.01f);
		octaves = Mathf.Max (octaves, 1);
		lacunarity = Mathf.Max (lacunarity, 1);
		persistance = Mathf.Clamp01 (persistance);
		ridgedness = Mathf.Clamp01 (ridgedness);
		warpStrength = Mathf.Max (warpStrength, 0);
		warpScale = Mathf.Max (warpScale, 0.01f);
	}
}
