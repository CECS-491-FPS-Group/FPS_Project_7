using UnityEngine;
using System.Collections;

[CreateAssetMenu()]
/// <summary>Noise, falloff and height curve for the terrain.</summary>
public class HeightMapSettings : UpdatableData {

	public NoiseSettings noiseSettings;

	public bool useFalloff;

	public float heightMultiplier;
	public AnimationCurve heightCurve;

	[Tooltip("Number of flat shelves the height range is split into. 0 disables terracing.")]
	[Min(0)]
	public int terraceSteps;
	[Tooltip("0 leaves the terrain smooth, 1 gives near-vertical risers between shelves.")]
	[Range(0,1)]
	public float terraceStrength;

	public float minHeight {
		get {
			return heightMultiplier * heightCurve.Evaluate (0);
		}
	}

	public float maxHeight {
		get {
			return heightMultiplier * heightCurve.Evaluate (1);
		}
	}

	#if UNITY_EDITOR

	protected override void OnValidate() {
		noiseSettings.ValidateValues ();
		base.OnValidate ();
	}
	#endif

}
