using System;
using UnityEngine;

/// <summary>Gaussian process regression (Rasmussen and Williams 2006, chapter 2) for predicting how raters will score a map.
///
/// With tens to a few hundred ratings, a GP is the standard choice: it interpolates smoothly between rated maps, and its predictive
/// standard deviation is a calibrated measure of how unsure it is, which drives exploration (which map to rate next) and caution (which
/// map to play). Inputs are standardised; each input is also weighted by a relevance factor (from the random forest's feature importance)
/// so irrelevant inputs do not swamp the distance. The length scale and noise level are chosen by maximising the log marginal likelihood
/// over a small grid, the textbook way to fit GP hyperparameters. Only the training data and hyperparameters are saved; the Cholesky
/// factor is recomputed on first use, which keeps the JSON small.</summary>
[Serializable]
public sealed class GaussianProcess
{
    /// <summary>Training rows beyond this are subsampled; the cost grows with the cube of the row count.</summary>
    public const int MaxRows = 700;

    public int dimensions;
    public int count;
    public float[] inputs = new float[0];
    public float[] targets = new float[0];
    public float[] featureMean = new float[0];
    public float[] featureScale = new float[0];
    public float[] relevance = new float[0];
    public float targetMean;
    public float lengthScale = 1f;
    public float signalVariance = 1f;
    public float noiseVariance = 0.2f;
    public float logLikelihood;

    [NonSerialized] double[] cholesky;
    [NonSerialized] double[] alpha;

    public bool IsTrained
    {
        get { return count > 0 && inputs != null && inputs.Length == count * dimensions; }
    }

    /// <summary>Fits a GP to rows <paramref name="x"/> and targets <paramref name="y"/>. <paramref name="relevanceWeights"/> may be null.</summary>
    public static GaussianProcess Train(float[][] x, float[] y, float[] relevanceWeights, int seed = 1)
    {
        GaussianProcess gp = new GaussianProcess();
        if (x == null || x.Length < 3)
        {
            return gp;
        }

        int[] rows = Subsample(x.Length, MaxRows, seed);
        int n = rows.Length;
        int d = x[0].Length;
        gp.dimensions = d;
        gp.count = n;

        // Standardise every input; constant columns keep a scale of 1 so they contribute nothing.
        gp.featureMean = new float[d];
        gp.featureScale = new float[d];
        for (int j = 0; j < d; j++)
        {
            double sum = 0, sumSq = 0;
            foreach (int i in rows)
            {
                sum += x[i][j];
                sumSq += x[i][j] * (double)x[i][j];
            }
            double mean = sum / n;
            double std = Math.Sqrt(Math.Max(0.0, sumSq / n - mean * mean));
            gp.featureMean[j] = (float)mean;
            gp.featureScale[j] = std > 1e-6 ? (float)std : 1f;
        }

        gp.relevance = new float[d];
        for (int j = 0; j < d; j++)
        {
            gp.relevance[j] = relevanceWeights != null && j < relevanceWeights.Length ? Mathf.Max(0f, relevanceWeights[j]) : 1f;
        }

        gp.inputs = new float[n * d];
        gp.targets = new float[n];
        double targetSum = 0;
        foreach (int i in rows)
        {
            targetSum += y[i];
        }
        gp.targetMean = (float)(targetSum / n);
        double targetVar = 0;
        for (int r = 0; r < n; r++)
        {
            int i = rows[r];
            for (int j = 0; j < d; j++)
            {
                gp.inputs[r * d + j] = (x[i][j] - gp.featureMean[j]) / gp.featureScale[j];
            }
            gp.targets[r] = y[i] - gp.targetMean;
            targetVar += gp.targets[r] * (double)gp.targets[r];
        }
        targetVar = Math.Max(1e-4, targetVar / n);

        // Squared distances once; every hyperparameter candidate reuses them.
        double[] dist = new double[n * n];
        double[] sample = new double[Math.Min(n * (n - 1) / 2, 4000)];
        int sampled = 0;
        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                double s = gp.SquaredDistance(a, gp.inputs, b * d);
                dist[a * n + b] = s;
                dist[b * n + a] = s;
                if (sampled < sample.Length && (a + b) % 3 == 0)
                {
                    sample[sampled++] = s;
                }
            }
        }
        Array.Sort(sample, 0, sampled);
        double typical = sampled > 0 ? Math.Max(1e-3, sample[sampled / 2]) : 1.0;

        double[] lengthFactors = { 0.08, 0.15, 0.3, 0.6, 1.2, 2.4, 5.0 };
        double[] noiseShares = { 0.05, 0.1, 0.2, 0.35, 0.5, 0.7 };
        double bestLikelihood = double.NegativeInfinity;
        double bestLength = typical, bestSignal = targetVar, bestNoise = targetVar * 0.3;

        foreach (double factor in lengthFactors)
        {
            double length2 = typical * factor;
            foreach (double share in noiseShares)
            {
                double signal = targetVar * (1.0 - share);
                double noise = targetVar * share;
                double likelihood = LogMarginalLikelihood(dist, gp.targets, n, length2, signal, noise);
                if (likelihood > bestLikelihood)
                {
                    bestLikelihood = likelihood;
                    bestLength = length2;
                    bestSignal = signal;
                    bestNoise = noise;
                }
            }
        }

        gp.lengthScale = (float)Math.Sqrt(bestLength);
        gp.signalVariance = (float)bestSignal;
        gp.noiseVariance = (float)bestNoise;
        gp.logLikelihood = (float)bestLikelihood;
        return gp;
    }

    /// <summary>Predicted target and its standard deviation (including rater noise) for one input row.</summary>
    public void Predict(float[] row, out float mean, out float std)
    {
        if (!IsTrained || row == null)
        {
            mean = targetMean;
            std = 1f;
            return;
        }
        EnsureFactorised();

        int n = count;
        int d = dimensions;
        float[] z = new float[d];
        for (int j = 0; j < d && j < row.Length; j++)
        {
            z[j] = (row[j] - featureMean[j]) / featureScale[j];
        }

        double length2 = lengthScale * (double)lengthScale;
        double[] k = new double[n];
        double m = 0;
        for (int i = 0; i < n; i++)
        {
            double s = 0;
            for (int j = 0; j < d; j++)
            {
                double diff = z[j] - inputs[i * d + j];
                s += relevance[j] * diff * diff;
            }
            k[i] = signalVariance * Math.Exp(-0.5 * s / length2);
            m += k[i] * alpha[i];
        }

        // Predictive variance: k** - v'v with L v = k.
        double[] v = ForwardSolve(cholesky, k, n);
        double vv = 0;
        for (int i = 0; i < n; i++)
        {
            vv += v[i] * v[i];
        }
        double variance = Math.Max(1e-6, signalVariance - vv + noiseVariance);
        mean = (float)(m + targetMean);
        std = (float)Math.Sqrt(variance);
    }

    double SquaredDistance(int row, float[] other, int otherOffset)
    {
        double s = 0;
        int d = dimensions;
        for (int j = 0; j < d; j++)
        {
            double diff = inputs[row * d + j] - other[otherOffset + j];
            s += relevance[j] * diff * diff;
        }
        return s;
    }

    void EnsureFactorised()
    {
        if (cholesky != null)
        {
            return;
        }
        int n = count;
        int d = dimensions;
        double length2 = lengthScale * (double)lengthScale;
        double[] k = new double[n * n];
        for (int a = 0; a < n; a++)
        {
            for (int b = a; b < n; b++)
            {
                double value = signalVariance * Math.Exp(-0.5 * SquaredDistance(a, inputs, b * d) / length2);
                if (a == b)
                {
                    value += noiseVariance + 1e-6;
                }
                k[a * n + b] = value;
                k[b * n + a] = value;
            }
        }
        cholesky = Cholesky(k, n);
        double[] y = new double[n];
        for (int i = 0; i < n; i++)
        {
            y[i] = targets[i];
        }
        alpha = BackSolve(cholesky, ForwardSolve(cholesky, y, n), n);
    }

    static double LogMarginalLikelihood(double[] dist, float[] y, int n, double length2, double signal, double noise)
    {
        double[] k = new double[n * n];
        for (int a = 0; a < n; a++)
        {
            for (int b = a; b < n; b++)
            {
                double value = a == b ? signal + noise + 1e-6 : signal * Math.Exp(-0.5 * dist[a * n + b] / length2);
                k[a * n + b] = value;
                k[b * n + a] = value;
            }
        }
        double[] l = Cholesky(k, n);
        if (l == null)
        {
            return double.NegativeInfinity;
        }
        double[] target = new double[n];
        for (int i = 0; i < n; i++)
        {
            target[i] = y[i];
        }
        double[] alpha = BackSolve(l, ForwardSolve(l, target, n), n);
        double fit = 0, logDet = 0;
        for (int i = 0; i < n; i++)
        {
            fit += target[i] * alpha[i];
            logDet += Math.Log(l[i * n + i]);
        }
        return -0.5 * fit - logDet - 0.5 * n * Math.Log(2.0 * Math.PI);
    }

    /// <summary>Lower-triangular L with L L' = A (row-major), or null when A is not positive definite.</summary>
    static double[] Cholesky(double[] a, int n)
    {
        double[] l = new double[n * n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j <= i; j++)
            {
                double sum = a[i * n + j];
                for (int k = 0; k < j; k++)
                {
                    sum -= l[i * n + k] * l[j * n + k];
                }
                if (i == j)
                {
                    if (sum <= 0)
                    {
                        return null;
                    }
                    l[i * n + i] = Math.Sqrt(sum);
                }
                else
                {
                    l[i * n + j] = sum / l[j * n + j];
                }
            }
        }
        return l;
    }

    static double[] ForwardSolve(double[] l, double[] b, int n)
    {
        double[] x = new double[n];
        for (int i = 0; i < n; i++)
        {
            double sum = b[i];
            for (int k = 0; k < i; k++)
            {
                sum -= l[i * n + k] * x[k];
            }
            x[i] = sum / l[i * n + i];
        }
        return x;
    }

    static double[] BackSolve(double[] l, double[] b, int n)
    {
        double[] x = new double[n];
        for (int i = n - 1; i >= 0; i--)
        {
            double sum = b[i];
            for (int k = i + 1; k < n; k++)
            {
                sum -= l[k * n + i] * x[k];
            }
            x[i] = sum / l[i * n + i];
        }
        return x;
    }

    static int[] Subsample(int total, int limit, int seed)
    {
        int[] all = new int[total];
        for (int i = 0; i < total; i++)
        {
            all[i] = i;
        }
        if (total <= limit)
        {
            return all;
        }
        System.Random random = new System.Random(seed);
        for (int i = total - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            int t = all[i];
            all[i] = all[j];
            all[j] = t;
        }
        int[] chosen = new int[limit];
        Array.Copy(all, chosen, limit);
        Array.Sort(chosen);
        return chosen;
    }
}
