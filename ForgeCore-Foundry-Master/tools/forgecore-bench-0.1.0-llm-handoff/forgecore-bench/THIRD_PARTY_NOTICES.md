# Third-Party Integration Notice

No third-party benchmark source code or binary is distributed in this package. The following optional adapters interoperate with software installed separately by the operator:

| Software | Upstream license | ForgeCore integration boundary |
|---|---|---|
| llama.cpp / llama-bench | MIT | Launch executable and parse JSONL output |
| Blender | GPL-2.0-or-later | Launch executable with a ForgeCore-owned procedural scene script |
| Phoronix Test Suite | GPL-3.0 | Launch executable for an allowlisted OpenBenchmarking profile |
| ASKAP benchmarks | GPL-2.0 | Invoked through the Phoronix/OpenBenchmarking profile |
| OllamaDiffuser | MIT | Call its separately running REST API |

Because these programs are not copied into this distribution, their license texts and author credits are not reproduced here. If a future ForgeCore release redistributes any of them, that release must include the notices, source availability, and attribution required by the applicable license.

Model files used by llama.cpp or OllamaDiffuser are separate works with separate licenses. ForgeCore Bench does not download or redistribute model weights.

