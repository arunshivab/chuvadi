# Chuvadi.Structured security model

Report attachments come from anyone.

- **Entity bombs and external entities** (billion laughs, XXE over file and http): DTD processing is prohibited, no
  resolver is set, and an entity budget is a second guard. All are refused, with any limits.
- **Decompression bombs:** the output size and the ratio are checked against the bytes actually produced (gzip, and
  zip through Chuvadi.Zip's limits). A 32 MiB run of zeros is refused at the ratio limit.
- **Depth:**
  - The BCL `XmlReader` has no depth limit, so ours counts depth.
  - The XML tree is built with an explicit stack, attaching each element at its end tag. `XContainer.Add` walks the
    parent chain, so building top-down was quadratic: 100,000 levels took about 60 s, and now take 52 ms.
  - JSON depth is checked in a first `Utf8JsonReader` pass, before any tree is built.
- **Size:** input, node count and string length are checked as reading goes.
- **Report warnings (0.2.0):** at most 1,000 per report, then counted (`WarningsNotRecorded`); one per element or
  member, so a report full of extensions cannot grow the list past that. The walk uses a stack, not recursion, and
  is bounded by the node limit.
- **Encodings:** strict. Invalid bytes are refused, and no process-wide encoding provider is registered.
- **Exceptions:** only the documented ones. Mutation-fuzz tested: 6,000 inputs every run, and 200,000 on demand with
  `CHUVADI_FUZZ_LONG=1`, through all four readers.
- **Known cost:** with `ForTrustedInput()`, extremely deep JSON (100,000 levels) takes a few seconds inside the BCL's
  `JsonDocument`. The default depth limit of 64 never allows that.
