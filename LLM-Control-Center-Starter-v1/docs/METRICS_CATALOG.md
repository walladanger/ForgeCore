# Benchmark and Telemetry Metrics Catalog

This catalog defines what LLM Control Center should attempt to measure.

Not every runtime or GPU exposes every metric. Each result must include:

- source
- confidence
- units
- sampling interval
- availability
- whether the value is actual, reported, inferred, or estimated

---

# 1. Model fit and memory placement

- Model file size
- Model parameter count
- Quantization format
- Quantization bits per weight
- Total model memory footprint
- GPU-resident model memory
- CPU-resident model memory
- Disk-mapped model memory
- KV-cache size
- KV-cache location
- Compute-buffer size
- Runtime overhead
- Free VRAM before load
- Free VRAM after load
- Peak VRAM
- VRAM fragmentation where available
- Allocated versus reserved memory
- Number of GPUs used
- Layers per GPU
- Tensor split per GPU
- CPU offload percentage
- GPU offload percentage
- Effective context limit
- Requested context limit
- Maximum safe context estimate
- Out-of-memory events
- Allocation retry count
- Model load duration
- Model unload duration

---

# 2. Inference speed and responsiveness

- Time to first token
- Time to first visible output
- Prompt ingestion duration
- Prompt tokens per second
- Generation tokens per second
- End-to-end request duration
- Median token latency
- P95 token latency
- P99 token latency
- Inter-token latency variance
- Warm-start latency
- Cold-start latency
- Model load latency
- Queue wait time
- Scheduler delay
- Tool-call round-trip time
- API serialization/deserialization time
- Network latency for remote runtimes
- Streaming stall count
- Longest streaming stall
- Tokens generated before first tool call
- Total generated tokens
- Total prompt tokens
- Cached prompt tokens where reported
- Reused prefix-cache tokens
- Speculative decoding acceptance rate
- Draft tokens generated
- Draft tokens accepted

---

# 3. GPU metrics

Per GPU:

- GPU utilization
- SM utilization where available
- Tensor-core utilization where available
- Memory-controller utilization
- Encoder/decoder utilization
- Copy-engine utilization
- VRAM used
- VRAM free
- VRAM total
- GPU temperature
- Memory-junction temperature where available
- Hotspot temperature where available
- Fan speed
- Board power
- Power limit
- Performance state
- Core clock
- Memory clock
- Effective clock
- Voltage telemetry where read-only and available
- Thermal throttle reason
- Power throttle reason
- Reliability throttle reason
- Utilization throttle reason
- PCIe generation
- PCIe link width
- PCIe transmit throughput
- PCIe receive throughput
- NVLink presence
- NVLink throughput where available
- ECC state and errors where supported
- Xid or driver error events
- GPU reset events
- Driver version
- CUDA capability
- Compute mode
- Persistence mode
- MIG mode where relevant
- Per-process GPU memory
- Per-process GPU utilization where available

---

# 4. CPU metrics

- Overall CPU utilization
- Per-core utilization
- Logical versus physical core count
- Current clock
- effective clock
- maximum clock
- package temperature
- package power
- process CPU utilization
- context switches
- interrupt rate
- DPC activity on Windows
- CPU run queue
- thread count
- active inference threads
- NUMA node
- NUMA locality
- cache misses where accessible
- instructions per cycle where accessible
- CPU throttling
- processor power state
- process priority
- processor affinity

---

# 5. RAM and memory-system metrics

- Total physical RAM
- Used RAM
- Available RAM
- Process working set
- Process private bytes
- committed memory
- commit limit
- page-file use
- hard page faults
- soft page faults
- memory compression
- swap use on Linux
- swap-in rate
- swap-out rate
- memory bandwidth where measurable
- pinned memory
- shared memory
- memory-mapped model pages
- page-cache usage
- NUMA node allocation
- out-of-memory events
- garbage-collection pauses for managed components

---

# 6. Storage and model-loading metrics

- Model storage path
- storage type
- interface
- available capacity
- read throughput
- write throughput
- read latency
- queue depth
- model load bytes
- model load duration
- cache hit behavior
- disk utilization
- filesystem
- compression
- antivirus scan interference indicators where detectable
- model integrity/hash status
- duplicate model storage
- temporary storage use

---

# 7. PCIe and interconnect metrics

Where available:

- PCIe generation
- negotiated link width
- maximum link width
- link speed
- transmit throughput
- receive throughput
- replay/error counters
- topology
- shared root complex
- peer-to-peer capability
- peer access enabled
- BAR1 usage
- Resizable BAR status
- NVLink status
- NVLink throughput
- transfer time between pipeline stages
- host-to-device copy time
- device-to-host copy time
- device-to-device copy time

These metrics are particularly important for mixed-GPU evaluation.

---

# 8. Power, energy, and cost

- Current wall power
- Current GPU board power
- Current CPU package power
- session average power
- session peak power
- idle baseline power
- active inference delta
- energy per request
- energy per session
- energy per generated token
- energy per million tokens
- energy per successful task
- energy per tool call
- 7-day energy history
- cost per request
- cost per session
- cost per million tokens
- cost per successful task
- electricity rate
- rate-plan version
- taxes/surcharges
- power-source type
- source confidence
- meter sampling rate
- PSU efficiency estimate where used

---

# 9. Thermal and cooling behavior

- GPU temperature
- memory temperature
- hotspot temperature
- CPU package temperature
- motherboard temperature where available
- fan speed
- pump speed where available
- thermal throttle count
- thermal throttle duration
- temperature rise from idle
- time to thermal steady state
- cooldown duration
- ambient temperature if external sensor exists
- performance degradation over long sessions
- clock stability
- power stability

---

# 10. Runtime behavior

- runtime name
- version
- API compatibility
- process uptime
- process restarts
- crash count
- health-check failures
- loaded models
- model load count
- model eviction count
- concurrent requests
- queue depth
- request failures
- timeout count
- cancellation count
- malformed output count
- invalid JSON count
- invalid tool-call schema count
- context truncation count
- effective context
- prompt-template version
- chat-template version
- scheduler configuration
- batch size
- parallel request count
- flash-attention state
- KV-cache type
- prefix-cache state
- speculative decoding state

---

# 11. Agent and tool-use metrics

- agent name and version
- model selected
- endpoint selected
- profile selected
- total agent turns
- total model turns
- tool calls attempted
- tool calls succeeded
- tool calls failed
- invalid tool arguments
- repeated identical tool calls
- tool retries
- shell commands executed
- command failures
- timeout count
- permission denials
- MCP server startup failures
- MCP call latency
- skill selected
- incorrect skill selection
- files read
- files written
- files deleted
- lines added
- lines removed
- diff size
- Git commits created
- rollback count
- tests executed
- tests passed
- tests failed
- lint failures
- build failures
- recovery attempts
- user clarifications required
- goal restatements required
- agent abandonment
- task completion status

---

# 12. Quality and task-completion metrics

- benchmark task ID
- benchmark version
- expected outputs
- build success
- test pass rate
- hidden-test pass rate where available
- static-analysis result
- lint result
- security-scan result
- functional acceptance checks
- regression count
- hallucinated file count
- unauthorized file change count
- requirement coverage
- task-completion score
- human rating
- reviewer-model rating
- reproducibility
- number of attempts
- time to successful completion
- cost to successful completion
- energy to successful completion

A benchmark should not rely only on a model-generated self-score.

---

# 13. Stability and reliability metrics

- process crash count
- GPU driver reset count
- out-of-memory count
- API error rate
- timeout rate
- malformed response rate
- tool failure rate
- retry rate
- session recovery success
- checkpoint recovery
- incomplete output count
- context-loss indicators
- repeated clarification requests
- output consistency across repeated runs
- benchmark variance
- thermal degradation
- long-run token-rate degradation
- memory leak indicators
- handle count
- thread-count growth

---

# 14. Mixed-GPU comparison metrics

- GPUs selected
- split method
- split proportions
- layers per GPU
- VRAM per GPU
- peak VRAM per GPU
- utilization per GPU
- power per GPU
- temperature per GPU
- clock stability per GPU
- PCIe throughput
- synchronization wait time where available
- slowest-stage time
- pipeline bubble time where available
- CPU offload avoided
- model-fit outcome
- token-rate change
- latency change
- energy change
- task-quality change
- stability change
- whether the second GPU improved, regressed, or only enabled model fit

---

# 15. Comparison validity

Every comparison must record:

- baseline run ID
- changed run ID
- exact changed parameters
- all unchanged parameters
- hardware equality
- thermal-state similarity
- background-load similarity
- model equality
- quantization equality
- benchmark equality
- sample count
- variance
- confidence
- invalidating differences

Use cautious labels:

- Improved
- Regressed
- No material change
- Faster in this run
- Lower energy in this run
- Inconclusive
- Invalid comparison
