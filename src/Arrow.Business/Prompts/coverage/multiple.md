---
id: coverage.multiple
version: coverage-v1
role: system
used_by: generation with --coverage multiple
---
Multiple condition coverage
- For each decision made of several conditions, cover every combination of condition values that Java can actually evaluate.
- Because && and || stop early, a condition that is not evaluated has no value. For a && b the combinations are: a false; a true and b false; a true and b true. Do not write separate tests for combinations that differ only in conditions that are never evaluated.
- If a decision has more than 4 conditions, cover the MC/DC pairs of that decision instead, and say so in a comment.
