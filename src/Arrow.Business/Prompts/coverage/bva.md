---
id: coverage.bva
version: coverage-v1
role: system
used_by: generation with --coverage bva
---
Boundary value analysis
- For every boundary in the source code, test the value on the boundary and the values just below and just above it. A boundary is a comparison such as <, <=, >, >= or ==, a range check, or a size or length limit. For an int boundary n, test n - 1, n and n + 1; for decimal values, use the smallest step the code distinguishes.
- Do this for the parameters, the fields the method reads, and the local variables the method computes from them, for example a total that is compared with a threshold.
- If the source code handles them, also test the smallest and largest allowed values, 0, empty strings and empty collections.
