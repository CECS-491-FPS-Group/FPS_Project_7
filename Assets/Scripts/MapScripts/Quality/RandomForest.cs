using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>One decision tree stored as flat arrays so JsonUtility can save it. A node with feature -1 is a leaf.</summary>
[Serializable]
public sealed class DecisionTree
{
    public int[] feature;
    public float[] threshold;
    public int[] left;
    public int[] right;
    public float[] value;

    public float Predict(float[] x)
    {
        int node = 0;
        while (feature[node] >= 0)
        {
            node = x[feature[node]] <= threshold[node] ? left[node] : right[node];
        }
        return value[node];
    }
}

/// <summary>Random forest for small tabular data (Breiman 2001). Regression uses variance reduction; classification uses Gini impurity and
/// predicts the probability of the positive class. The spread of per-tree predictions is the uncertainty used for active learning.</summary>
[Serializable]
public sealed class RandomForest
{
    public DecisionTree[] trees = new DecisionTree[0];
    public int featureCount;
    public bool classification;

    [Serializable]
    public struct Options
    {
        public int Trees;
        public int MaxDepth;
        public int MinLeaf;
        /// <summary>Fraction of features tried at each split. A third suits regression, the square root suits classification.</summary>
        public float FeatureFraction;
        public int Seed;

        public static Options Regression(int features)
        {
            return new Options { Trees = 300, MaxDepth = 14, MinLeaf = 3, FeatureFraction = 1f / 3f, Seed = 1 };
        }

        public static Options Classification(int features)
        {
            return new Options { Trees = 300, MaxDepth = 14, MinLeaf = 2, FeatureFraction = Mathf.Sqrt(features) / Mathf.Max(1, features), Seed = 2 };
        }
    }

    public bool IsTrained
    {
        get { return trees != null && trees.Length > 0; }
    }

    public float Predict(float[] x)
    {
        float sum = 0f;
        for (int i = 0; i < trees.Length; i++)
        {
            sum += trees[i].Predict(x);
        }
        return trees.Length == 0 ? 0f : sum / trees.Length;
    }

    /// <summary>Mean and standard deviation across trees.</summary>
    public void Predict(float[] x, out float mean, out float std)
    {
        double sum = 0;
        double squares = 0;
        for (int i = 0; i < trees.Length; i++)
        {
            float p = trees[i].Predict(x);
            sum += p;
            squares += p * p;
        }
        int n = Mathf.Max(1, trees.Length);
        mean = (float)(sum / n);
        std = (float)Math.Sqrt(Math.Max(0.0, squares / n - mean * (double)mean));
    }

    /// <summary>Trains on rows <paramref name="x"/> with targets <paramref name="y"/> (0 or 1 for classification). Returns out-of-bag predictions, NaN where a row was never out of bag.</summary>
    public static RandomForest Train(float[][] x, float[] y, bool classify, Options options, out float[] outOfBag)
    {
        int rows = x.Length;
        int features = rows > 0 ? x[0].Length : 0;
        RandomForest forest = new RandomForest
        {
            featureCount = features,
            classification = classify,
            trees = new DecisionTree[Mathf.Max(1, options.Trees)]
        };

        double[] oobSum = new double[rows];
        int[] oobCount = new int[rows];
        System.Random rng = new System.Random(options.Seed);
        int tryFeatures = Mathf.Clamp(Mathf.RoundToInt(features * options.FeatureFraction), 1, Mathf.Max(1, features));

        for (int t = 0; t < forest.trees.Length; t++)
        {
            int[] sample = new int[rows];
            bool[] inBag = new bool[rows];
            for (int i = 0; i < rows; i++)
            {
                sample[i] = rng.Next(rows);
                inBag[sample[i]] = true;
            }

            TreeBuilder builder = new TreeBuilder(x, y, classify, options, tryFeatures, rng);
            forest.trees[t] = builder.Build(sample);

            for (int i = 0; i < rows; i++)
            {
                if (!inBag[i])
                {
                    oobSum[i] += forest.trees[t].Predict(x[i]);
                    oobCount[i]++;
                }
            }
        }

        outOfBag = new float[rows];
        for (int i = 0; i < rows; i++)
        {
            outOfBag[i] = oobCount[i] > 0 ? (float)(oobSum[i] / oobCount[i]) : float.NaN;
        }
        return forest;
    }

    /// <summary>Total split gain per feature across all trees, normalised to sum to 1. Shows which inputs the ratings depend on.</summary>
    public float[] FeatureImportance()
    {
        float[] importance = new float[featureCount];
        // Gain is not stored, so approximate it by counting splits weighted by depth: shallow splits matter more.
        for (int t = 0; t < trees.Length; t++)
        {
            Accumulate(trees[t], 0, 1f, importance);
        }
        float total = 0f;
        for (int i = 0; i < importance.Length; i++)
        {
            total += importance[i];
        }
        if (total > 0f)
        {
            for (int i = 0; i < importance.Length; i++)
            {
                importance[i] /= total;
            }
        }
        return importance;
    }

    static void Accumulate(DecisionTree tree, int node, float weight, float[] importance)
    {
        int f = tree.feature[node];
        if (f < 0)
        {
            return;
        }
        importance[f] += weight;
        Accumulate(tree, tree.left[node], weight * 0.5f, importance);
        Accumulate(tree, tree.right[node], weight * 0.5f, importance);
    }

    sealed class TreeBuilder
    {
        readonly float[][] x;
        readonly float[] y;
        readonly bool classify;
        readonly Options options;
        readonly int tryFeatures;
        readonly System.Random rng;
        readonly List<int> feature = new List<int>();
        readonly List<float> threshold = new List<float>();
        readonly List<int> left = new List<int>();
        readonly List<int> right = new List<int>();
        readonly List<float> value = new List<float>();
        readonly int[] featureOrder;

        public TreeBuilder(float[][] x, float[] y, bool classify, Options options, int tryFeatures, System.Random rng)
        {
            this.x = x;
            this.y = y;
            this.classify = classify;
            this.options = options;
            this.tryFeatures = tryFeatures;
            this.rng = rng;
            int features = x.Length > 0 ? x[0].Length : 0;
            featureOrder = new int[features];
            for (int i = 0; i < features; i++)
            {
                featureOrder[i] = i;
            }
        }

        public DecisionTree Build(int[] sample)
        {
            Grow(new List<int>(sample), 0);
            return new DecisionTree
            {
                feature = feature.ToArray(),
                threshold = threshold.ToArray(),
                left = left.ToArray(),
                right = right.ToArray(),
                value = value.ToArray()
            };
        }

        int Grow(List<int> rows, int depth)
        {
            int node = feature.Count;
            feature.Add(-1);
            threshold.Add(0f);
            left.Add(-1);
            right.Add(-1);
            value.Add(Mean(rows));

            if (depth >= options.MaxDepth || rows.Count < options.MinLeaf * 2 || Pure(rows))
            {
                return node;
            }

            int bestFeature = -1;
            float bestThreshold = 0f;
            double bestScore = Impurity(rows) * rows.Count;
            double parentScore = bestScore;

            // Partial Fisher-Yates shuffle picks the features to try at this node.
            for (int k = 0; k < tryFeatures && k < featureOrder.Length; k++)
            {
                int swap = k + rng.Next(featureOrder.Length - k);
                int f = featureOrder[swap];
                featureOrder[swap] = featureOrder[k];
                featureOrder[k] = f;

                float splitThreshold;
                double score;
                if (BestSplit(rows, f, out splitThreshold, out score) && score < bestScore - 1e-9)
                {
                    bestScore = score;
                    bestFeature = f;
                    bestThreshold = splitThreshold;
                }
            }

            if (bestFeature < 0 || bestScore >= parentScore - 1e-9)
            {
                return node;
            }

            List<int> leftRows = new List<int>();
            List<int> rightRows = new List<int>();
            for (int i = 0; i < rows.Count; i++)
            {
                if (x[rows[i]][bestFeature] <= bestThreshold)
                {
                    leftRows.Add(rows[i]);
                }
                else
                {
                    rightRows.Add(rows[i]);
                }
            }

            if (leftRows.Count < options.MinLeaf || rightRows.Count < options.MinLeaf)
            {
                return node;
            }

            feature[node] = bestFeature;
            threshold[node] = bestThreshold;
            int l = Grow(leftRows, depth + 1);
            int r = Grow(rightRows, depth + 1);
            left[node] = l;
            right[node] = r;
            return node;
        }

        /// <summary>Scans thresholds between sorted values, scoring the weighted child impurity (sum of squared errors, or Gini times count).</summary>
        bool BestSplit(List<int> rows, int f, out float bestThreshold, out double bestScore)
        {
            int n = rows.Count;
            int[] order = rows.ToArray();
            float[] keys = new float[n];
            for (int i = 0; i < n; i++)
            {
                keys[i] = x[order[i]][f];
            }
            Array.Sort(keys, order);

            double totalSum = 0;
            double totalSquares = 0;
            for (int i = 0; i < n; i++)
            {
                double v = y[order[i]];
                totalSum += v;
                totalSquares += v * v;
            }

            double leftSum = 0;
            double leftSquares = 0;
            bestScore = double.MaxValue;
            bestThreshold = 0f;
            bool found = false;

            for (int i = 0; i < n - 1; i++)
            {
                double v = y[order[i]];
                leftSum += v;
                leftSquares += v * v;
                int leftCount = i + 1;
                int rightCount = n - leftCount;
                if (keys[i] == keys[i + 1] || leftCount < options.MinLeaf || rightCount < options.MinLeaf)
                {
                    continue;
                }

                double rightSum = totalSum - leftSum;
                double score;
                if (classify)
                {
                    double pl = leftSum / leftCount;
                    double pr = rightSum / rightCount;
                    score = leftCount * 2 * pl * (1 - pl) + rightCount * 2 * pr * (1 - pr);
                }
                else
                {
                    double rightSquares = totalSquares - leftSquares;
                    score = (leftSquares - leftSum * leftSum / leftCount) + (rightSquares - rightSum * rightSum / rightCount);
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    bestThreshold = (keys[i] + keys[i + 1]) * 0.5f;
                    found = true;
                }
            }
            return found;
        }

        double Impurity(List<int> rows)
        {
            double sum = 0;
            double squares = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                double v = y[rows[i]];
                sum += v;
                squares += v * v;
            }
            double mean = sum / Mathf.Max(1, rows.Count);
            return classify ? 2 * mean * (1 - mean) : squares / Mathf.Max(1, rows.Count) - mean * mean;
        }

        float Mean(List<int> rows)
        {
            double sum = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                sum += y[rows[i]];
            }
            return rows.Count == 0 ? 0f : (float)(sum / rows.Count);
        }

        bool Pure(List<int> rows)
        {
            float first = y[rows[0]];
            for (int i = 1; i < rows.Count; i++)
            {
                if (y[rows[i]] != first)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
