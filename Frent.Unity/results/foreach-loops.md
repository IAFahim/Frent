# ForEach loops in Unity

Measured on 2026-12-26 in an IL2CPP player of Unity 7000.0.0a22 with Burst, Linux x64, AMD Ryzen 5 8500G (6 cores, 12
threads), worlds on `new FrentUnityAllocator()`. Each job runs twice, as a user writes it ("now") and with a call that
keeps the source generator away from it ("before"), through `ScheduleForEach`. Median nanoseconds per entity. "One thread"
is with `JobsUtility.JobWorkerCount = 0`, "all" is the main thread and 11 job workers.

Every job but `Sine` and `Wave` gave the same bits both ways. Those two differ by at most 2 units in the last place,
because Burst has its own vector versions of `math.sin`.

| Job | Entities | One thread: before | now | All: before | now |
|---|---:|---:|---:|---:|---:|
| Move | 10,000 | 0.576 | 0.229 | 0.620 | 0.555 |
| Move | 100,000 | 0.544 | 0.235 | 0.205 | 0.093 |
| Move | 1,000,000 | 1.379 | 0.910 | 0.616 | 0.655 |
| Gravity | 10,000 | 1.007 | 0.281 | 0.544 | 0.358 |
| Gravity | 100,000 | 0.956 | 0.280 | 0.291 | 0.132 |
| Gravity | 1,000,000 | 1.661 | 1.230 | 0.835 | 0.851 |
| Seek | 10,000 | 1.618 | 0.866 | 0.754 | 0.428 |
| Seek | 100,000 | 1.763 | 0.852 | 0.448 | 0.252 |
| Seek | 1,000,000 | 2.133 | 1.262 | 0.571 | 0.535 |
| Sine | 10,000 | 2.596 | 0.952 | 1.279 | 0.506 |
| Sine | 100,000 | 2.598 | 0.945 | 0.633 | 0.285 |
| Sine | 1,000,000 | 2.977 | 1.429 | 0.798 | 0.689 |
| Normalize | 10,000 | 1.781 | 0.795 | 0.912 | 0.420 |
| Normalize | 100,000 | 1.766 | 0.787 | 0.465 | 0.243 |
| Normalize | 1,000,000 | 2.153 | 1.358 | 0.745 | 0.638 |
| NormalizeSafe | 10,000 | 2.291 | 1.016 | 1.190 | 0.479 |
| NormalizeSafe | 100,000 | 2.298 | 1.009 | 0.596 | 0.275 |
| NormalizeSafe | 1,000,000 | 2.667 | 1.534 | 0.766 | 0.716 |
| Clamp | 10,000 | 0.873 | 0.261 | 0.469 | 0.342 |
| Clamp | 100,000 | 0.875 | 0.281 | 0.273 | 0.104 |
| Clamp | 1,000,000 | 1.553 | 1.096 | 0.661 | 0.614 |
| Lerp | 10,000 | 0.567 | 0.209 | 0.395 | 0.364 |
| Lerp | 100,000 | 0.557 | 0.243 | 0.207 | 0.097 |
| Lerp | 1,000,000 | 1.399 | 0.989 | 0.634 | 0.653 |
| Select | 10,000 | 0.606 | 0.216 | 0.397 | 0.340 |
| Select | 100,000 | 0.604 | 0.256 | 0.233 | 0.100 |
| Select | 1,000,000 | 1.388 | 1.059 | 0.619 | 0.651 |
| Bounce | 10,000 | 0.471 | 0.210 | 0.354 | 0.336 |
| Bounce | 100,000 | 0.453 | 0.252 | 0.181 | 0.095 |
| Bounce | 1,000,000 | 1.239 | 1.042 | 0.686 | 0.674 |
| Fields | 10,000 | 0.974 | 0.304 | 0.531 | 0.356 |
| Fields | 100,000 | 0.948 | 0.319 | 0.291 | 0.137 |
| Fields | 1,000,000 | 1.719 | 1.257 | 0.816 | 0.859 |
| Health | 10,000 | 0.105 | 0.105 | 0.325 | 0.334 |
| Health | 100,000 | 0.078 | 0.080 | 0.045 | 0.045 |
| Health | 1,000,000 | 0.319 | 0.283 | 0.145 | 0.146 |
| Floor | 10,000 | 0.368 | 0.096 | 0.446 | 0.332 |
| Floor | 100,000 | 0.348 | 0.079 | 0.138 | 0.051 |
| Floor | 1,000,000 | 0.562 | 0.308 | 0.138 | 0.127 |
| Flag | 10,000 | 0.477 | 0.168 | 0.352 | 0.316 |
| Flag | 100,000 | 0.445 | 0.189 | 0.164 | 0.072 |
| Flag | 1,000,000 | 0.893 | 0.690 | 0.314 | 0.343 |
| Copy | 10,000 | 0.442 | 0.151 | 0.346 | 0.313 |
| Copy | 100,000 | 0.419 | 0.161 | 0.164 | 0.065 |
| Copy | 1,000,000 | 0.839 | 0.537 | 0.349 | 0.342 |
| Sum2 | 10,000 | 0.277 | 0.152 | 0.306 | 0.314 |
| Sum2 | 100,000 | 0.301 | 0.173 | 0.115 | 0.063 |
| Sum2 | 1,000,000 | 0.851 | 0.622 | 0.325 | 0.310 |
| LenSq | 10,000 | 0.490 | 0.187 | 0.357 | 0.311 |
| LenSq | 100,000 | 0.470 | 0.211 | 0.188 | 0.074 |
| LenSq | 1,000,000 | 0.965 | 0.709 | 0.351 | 0.341 |
| Damage | 10,000 | 0.354 | 0.160 | 0.318 | 0.315 |
| Damage | 100,000 | 0.376 | 0.185 | 0.158 | 0.068 |
| Damage | 1,000,000 | 0.859 | 0.639 | 0.314 | 0.326 |
| Near | 10,000 | 0.747 | 0.251 | 0.436 | 0.310 |
| Near | 100,000 | 0.717 | 0.262 | 0.241 | 0.090 |
| Near | 1,000,000 | 1.038 | 0.834 | 0.363 | 0.302 |
| Height | 10,000 | 0.242 | 0.238 | 0.314 | 0.312 |
| Height | 100,000 | 0.221 | 0.220 | 0.082 | 0.082 |
| Height | 1,000,000 | 0.867 | 0.776 | 0.565 | 0.536 |
| Swizzle | 10,000 | 0.454 | 0.207 | 0.351 | 0.342 |
| Swizzle | 100,000 | 0.467 | 0.234 | 0.181 | 0.091 |
| Swizzle | 1,000,000 | 1.255 | 0.936 | 0.752 | 0.742 |
| Stop | 10,000 | 0.479 | 0.352 | 0.351 | 0.342 |
| Stop | 100,000 | 0.460 | 0.355 | 0.189 | 0.139 |
| Stop | 1,000,000 | 1.207 | 1.241 | 0.736 | 0.738 |
| Fade | 10,000 | 0.289 | 0.272 | 0.325 | 0.332 |
| Fade | 100,000 | 0.308 | 0.282 | 0.120 | 0.101 |
| Fade | 1,000,000 | 1.064 | 1.135 | 0.585 | 0.653 |
| Cross | 10,000 | 0.861 | 0.536 | 0.474 | 0.373 |
| Cross | 100,000 | 0.868 | 0.545 | 0.288 | 0.194 |
| Cross | 1,000,000 | 1.542 | 1.255 | 0.641 | 0.622 |
| Turn | 10,000 | 0.711 | 0.509 | 0.417 | 0.364 |
| Turn | 100,000 | 0.712 | 0.510 | 0.245 | 0.189 |
| Turn | 1,000,000 | 1.363 | 1.171 | 0.459 | 0.647 |
| Color | 10,000 | 0.494 | 0.302 | 0.364 | 0.340 |
| Color | 100,000 | 0.562 | 0.353 | 0.216 | 0.133 |
| Color | 1,000,000 | 1.777 | 1.588 | 1.029 | 1.040 |
| Vector | 10,000 | 0.583 | 0.212 | 0.376 | 0.341 |
| Vector | 100,000 | 0.604 | 0.254 | 0.212 | 0.103 |
| Vector | 1,000,000 | 1.402 | 1.030 | 0.666 | 0.662 |
| Cells | 10,000 | 0.559 | 0.210 | 0.395 | 0.366 |
| Cells | 100,000 | 0.549 | 0.247 | 0.206 | 0.099 |
| Cells | 1,000,000 | 1.428 | 1.046 | 0.638 | 0.647 |
| Double | 10,000 | 0.747 | 0.380 | 0.433 | 0.398 |
| Double | 100,000 | 0.818 | 0.477 | 0.276 | 0.185 |
| Double | 1,000,000 | 2.421 | 2.009 | 1.517 | 1.521 |
| Wave | 10,000 | 3.387 | 0.656 | 1.496 | 0.385 |
| Wave | 100,000 | 3.518 | 0.647 | 0.829 | 0.204 |
| Wave | 1,000,000 | 3.692 | 1.261 | 0.869 | 0.647 |
| Accelerate | 10,000 | 0.855 | 0.306 | 0.454 | 0.354 |
| Accelerate | 100,000 | 0.860 | 0.342 | 0.287 | 0.149 |
| Accelerate | 1,000,000 | 1.971 | 1.416 | 1.225 | 1.233 |
| IJobEntity | 10,000 | 1.011 | 0.282 | 0.579 | 0.365 |
| IJobEntity | 100,000 | 0.982 | 0.291 | 0.285 | 0.129 |
| IJobEntity | 1,000,000 | 1.662 | 1.252 | 0.856 | 0.830 |

Unity's Entities 7, the same job as an `IJobEntity` in an `ISystem`, `ScheduleParallel`, with the same worker counts:

| Job | Entities | One thread | All |
|---|---:|---:|---:|
| Move | 10,000 | 0.709 | 0.475 |
| Gravity | 10,000 | 1.165 | 0.553 |
| Move | 100,000 | 0.800 | 0.206 |
| Gravity | 100,000 | 1.159 | 0.298 |
| Move | 1,000,000 | 2.857 | 0.629 |
| Gravity | 1,000,000 | 3.572 | 0.712 |

The jobs. `p` and `v` are the two components, `Dt` and `Target` fields of the job:

| Job | `p`, `v` | Body |
|---|---|---|
| Move | `float3`, `float3` | `p.Value += v.Value * Dt;` |
| Gravity | `float3`, `float3` | `v.Value += new float3(0f, -9.81f, 0f) * Dt; p.Value += v.Value * Dt; if (p.Value.y < 0f) { p.Value.y = 0f; v.Value.y = -v.Value.y * 0.5f; }` |
| Seek | `float3`, `float3` | `float3 d = Target - p.Value; float len = math.length(d); if (len > 0.5f) p.Value += d / len * Dt; else p.Value = Target;` |
| Sine | `float3`, `float3` | `p.Value = math.sin(p.Value + v.Value * Dt);` |
| Normalize | `float3`, `float3` | `p.Value = math.normalize(p.Value + v.Value * Dt);` |
| NormalizeSafe | `float3`, `float3` | `v.Value = math.normalizesafe(v.Value + math.cross(p.Value, v.Value) * Dt, new float3(0f, 1f, 0f));` |
| Clamp | `float3`, `float3` | `p.Value = math.clamp(p.Value + v.Value * Dt, -Target, Target);` |
| Lerp | `float3`, `float3` | `p.Value = math.lerp(p.Value, v.Value, math.saturate(Dt));` |
| Select | `float3`, `float3` | `p.Value += math.select(v.Value, -v.Value, p.Value > Target) * Dt;` |
| Bounce | `float X, Y, Z`, `float X, Y, Z` | `if (p.Y < 1.6f) v.Y = -v.Y;` |
| Fields | `float X, Y, Z`, `float X, Y, Z` | `v.Y -= 9.81f * Dt; p.X += v.X * Dt; p.Y += v.Y * Dt; p.Z += v.Z * Dt; if (p.Y < 0f) { p.Y = 0f; v.Y *= -0.5f; }` |
| Health | `float`, `float` | `p.Value += v.Value * Dt; if (p.Value > 100f) p.Value = 100f;` |
| Floor | `float`, `float` | `if (p.Value < v.Value) p.Value = v.Value;` |
| Flag | `float3`, `float` | `if (p.Value.y < 0.5f) v.Value = p.Value.x;` |
| Copy | `float3`, `float` | `v.Value = p.Value.x;` |
| Sum2 | `float3`, `float` | `v.Value = p.Value.x + p.Value.y;` |
| LenSq | `float3`, `float` | `v.Value = math.lengthsq(p.Value);` |
| Damage | `float3`, `float` | `if (p.Value.y < 0.5f) v.Value -= Dt;` |
| Near | `float3`, `float` | `if (math.distancesq(p.Value, Target) < 1f) v.Value += Dt;` |
| Height | `float3`, `float` | `p.Value.y = v.Value;` |
| Swizzle | `float3`, `float3` | `p.Value = v.Value.zxy;` |
| Stop | `float3`, `float3` | `if (p.Value.y < 0.5f) v.Value = float3.zero;` |
| Fade | `float4`, `float` | `if (v.Value < 1f) p.Value.w = v.Value;` |
| Cross | `float3`, `float3` | `v.Value += math.cross(p.Value, v.Value) * Dt;` |
| Turn | `float3`, `float3` | `if (math.dot(p.Value, v.Value) > 0f) v.Value = -v.Value;` |
| Color | `float4`, `float4` | `p.Value = math.lerp(p.Value, v.Value, Dt); if (p.Value.w < 0.1f) p.Value.w = 0.1f;` |
| Vector | `Vector3`, `Vector3` | `p.Value += v.Value * Dt; if (p.Value.y < 0f) p.Value.y = 0f;` |
| Cells | `int3`, `int3` | `p.Value += v.Value; if (p.Value.y > 1000000) p.Value.y = 0;` |
| Double | `double3`, `double3` | `p.Value += v.Value * Dt; if (p.Value.y < 0.0) p.Value.y = 0.0;` |
| Wave | `float3`, `float3` | `p.Value.y = math.sin(p.Value.x + Dt) * v.Value.y;` |
| Accelerate | `float3`, `float3`, `float3` | three components: acceleration, velocity, position, and a floor |
| IJobEntity | `float3`, `float3` | `Gravity` as a generated `IJobEntity` |
