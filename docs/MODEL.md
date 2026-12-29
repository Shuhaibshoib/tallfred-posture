# The vision model

Tallfred looks for seven points: nose, eyes, ears and shoulders. It uses **MoveNet SinglePose Lightning**, which finds 17 body points in a 192 by 192 picture, through ONNX Runtime on one processor thread. No graphics card is needed.

**Why not the ready-made 8-bit files?** On the test PC they gave points that jumped around at random, and ran 3 to 13 times slower than full precision. Tallfred ships its own conversion instead:

- static quantization (QDQ, per channel, min-max), calibrated on photos from COCO128
- the first four convolutions and the output heads stay in 32-bit floating point
- 3.0 MB on disk, about 7 ms a look on an 11th-generation Core i7

**What it costs in accuracy**, against full precision on photos it wasn't calibrated with: median error 0.038 shoulder widths, 90th percentile 0.154. Look-to-look shake while sitting still is about 1 to 5%, against 0.4 to 2%. Tallfred's smoothing absorbs that.

**From points to posture.** Tallfred turns the points into ratios such as neck height divided by shoulder width, and compares them with ratios learned from the same person sitting upright. Nothing depends on height, weight, build or distance to the camera, because each person is only ever compared with themselves. If they also show Tallfred their slouch, each sign is reweighted so that slouch counts as one.

**Known limits.** One camera sees no depth. From beside the screen, head-forward and sideways slouches are hard to tell apart. In low light, or with the shoulders out of view, Tallfred notices less and says so.
