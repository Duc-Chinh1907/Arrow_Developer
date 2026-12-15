---
id: coverage.bva
version: coverage-v1
role: system
used_by: generation with --coverage bva
---
Boundary value analysis
- For every boundary in the source code, test three values: the value on the boundary, the value just below it, and the value just above it. A boundary is a comparison such as <, <=, >, >= or ==, a range check, or a size or length limit. For an int boundary n, test n - 1, n and n + 1. For a decimal boundary, use a small step such as 0.01, for example 2.49, 2.5 and 2.51 for x > 2.5, unless the source code rounds the value.
- For a decimal boundary such as x <= 0, the value just above is 0.01, not 1: do not replace a value next to the boundary with a value farther away.
- Each of these three values is a separate item to cover. The rule of the smallest set never drops one of them; it only lets one test case cover a boundary value of one input together with items of other inputs.
- Do this for the parameters, the fields the method reads, and the local variables the method computes from them, for example a total that is compared with a threshold.
- If the source code handles them, also test the smallest and largest allowed values, 0, empty strings and empty collections.
