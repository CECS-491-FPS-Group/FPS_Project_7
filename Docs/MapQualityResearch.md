# Learning what a good map is: research and design

FPS_Project_7 promises a never-before-seen map every match. Random parameters alone produce some unplayable maps (all water, split into islands, a single sniper hill), so the server needs a way to tell good from bad before a match starts. This note records the research behind the approach and how the implementation follows it.

## What kind of learning this is

The team labels maps in a test scene (score, good/bad, and too low / fine / too high per parameter). A model learns to predict those labels, and the server uses it to pick the best of several random candidates. That is **supervised learning from human ratings**, not reinforcement learning: nothing is learned by trial and error in an environment. It is the same as the reward-model stage of RLHF (Christiano et al. 2017; Ouyang et al. 2022) used for best-of-N selection, and in procedural content generation terms a learned evaluation function in a generate-and-test generator (Togelius et al. 2011).

## Choice of model

| Evidence | Finding |
|---|---|
| Grinsztajn et al. 2022, 45 datasets | Tree ensembles beat neural networks on tabular data at every tuning budget, and cope with uninformative inputs. |
| Shwartz-Ziv & Armon 2022 | Gradient-boosted trees beat deep tabular models and need far less tuning. |
| Fernández-Delgado et al. 2014, 121 small datasets | Random forests are the best family overall. |
| TabPFN (Hollmann et al. 2023, 2025) | Most accurate on small data, but needs Python and the training set at prediction time, so it cannot ship in a C# game server. |

Decision: a **random forest** written in C# (`RandomForest.cs`), because it needs almost no tuning, gives a free out-of-bag validation estimate, gives uncertainty from the spread of its trees, and runs anywhere Unity runs. Unity's inference package (Sentis) cannot load tree models, and ML.NET has known problems inside Unity builds, which ruled those out.

## Inputs and targets

- **Inputs:** about 20 measured metrics (water, walkable land, connectivity, slopes, point-of-interest fairness, roads, cover density, sightlines), the raw parameters, the parameters normalised to each climate's range, a one-hot climate, and the rule score. Metrics mean the same thing in every climate, which lets one model learn from all of them.
- **Score target:** each rater's 1 to 10 scores are standardised and shrunk toward the global average when a rater has few ratings, which removes harsh and generous raters (Li & Bampis 2017).
- **Good/bad target:** a separate classifier predicts the probability a map is good. It gates selection.
- **Parameter verdicts:** "too low" and "too high" flags narrow each climate's sampling range directly, with no model needed at runtime.

## Choosing which map to label next

Labelling is the expensive part, so the rating station picks maps that teach the model most (Settles 2009):

- The first 30 maps of each climate are spread evenly through the parameter space (a Halton sequence).
- After that: 20% random (also an unbiased test set), 40% where the model is least certain, and 40% where it predicts the best maps (an upper-confidence-bound rule, as in Srinivas et al. 2010).
- Every 10th map is an anchor shown to every rater, to measure how much raters agree. That agreement is the ceiling on any model's accuracy (Koo & Li 2016).

## Choosing the match map

1. Draw 24 random parameter sets with fresh seeds.
2. If the parameters-only model is good enough, keep the 8 it rates highest; otherwise take 8 at random.
3. Build the layout and metrics for those 8 (about 15 ms each, no meshes).
4. Reject any that fail the hard playability filter.
5. Rank the rest by the model's pessimistic score (mean minus half a standard deviation), drop those with a low predicted chance of being good, and pick at random among those close to the best. Picking among near-best keeps maps varied and guards against over-trusting a model that is optimistic about its top pick (Smith & Winkler 2006; Gao et al. 2023).

Until a climate has enough labels and the model beats the rules on it in cross-validation, the rules choose inside the learned ranges.

## When to trust the model

- At least 150 labelled maps in total and 30 in the climate.
- The model ranks held-out maps better than the rules in grouped 5-fold cross-validation (Spearman).
- The training report also simulates the actual decision: pick one of 8 random held-out maps by model, by rules and at random, and compare the scores of the picks.

## Pipeline self-test

Before any human ratings exist, `Tools > Map > Quality > Run Pipeline Self-Test` labels 270 real generated maps with a hidden synthetic rater (with per-rater bias and noise) and trains on them. The model recovered the hidden signal with a cross-validated Spearman of 0.70, against 0.35 for the hand-written rules (good/bad AUC 0.73). In the simulated best-of-8 pick the rules still chose slightly better maps, because each climate had only 30 labels; that is exactly why a climate only switches to the model once it beats the rules. This proves the plumbing works; only human ratings can make the model useful.

## References

- Breiman (2001). Random forests. Machine Learning 45. https://doi.org/10.1023/A:1010933404324
- Christiano et al. (2017). Deep reinforcement learning from human preferences. https://arxiv.org/abs/1706.03741
- Fernández-Delgado et al. (2014). Do we need hundreds of classifiers to solve real world classification problems? JMLR 15. https://jmlr.org/papers/v15/delgado14a.html
- Gao, Schulman, Hilton (2023). Scaling laws for reward model overoptimization. https://arxiv.org/abs/2210.10760
- Grinsztajn, Oyallon, Varoquaux (2022). Why do tree-based models still outperform deep learning on typical tabular data? https://arxiv.org/abs/2207.08815
- Hollmann et al. (2025). Accurate predictions on small data with a tabular foundation model. Nature 637. https://doi.org/10.1038/s41586-024-08328-6
- Karavolos, Liapis, Yannakakis (2017). Learning the patterns of balance in a multi-player shooter game. https://www.antoniosliapis.com/papers/learning_the_patterns_of_balance_in_a_multi-player_shooter_game.pdf
- Koo & Li (2016). A guideline of selecting and reporting intraclass correlation coefficients. https://pmc.ncbi.nlm.nih.gov/articles/PMC4913118/
- Li & Bampis (2017). Recover subjective quality scores from noisy measurements. https://arxiv.org/abs/1611.01715
- Ouyang et al. (2022). Training language models to follow instructions with human feedback. https://arxiv.org/abs/2203.02155
- Settles (2009). Active learning literature survey. https://burrsettles.com/pub/settles.activelearning.pdf
- Shwartz-Ziv & Armon (2022). Tabular data: deep learning is not all you need. https://arxiv.org/abs/2106.03253
- Smith & Winkler (2006). The optimizer's curse. Management Science. https://doi.org/10.1287/mnsc.1050.0451
- Srinivas et al. (2010). Gaussian process optimization in the bandit setting. https://arxiv.org/abs/0912.3995
- Togelius et al. (2011). Search-based procedural content generation: a taxonomy and survey. https://doi.org/10.1109/TCIAIG.2011.2148116
- Unity Sentis 2.6 supported operators (no ONNX-ML tree operators). https://docs.unity3d.com/Packages/com.unity.ai.inference@2.6/manual/supported-operators.html
