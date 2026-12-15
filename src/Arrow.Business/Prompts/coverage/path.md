---
id: coverage.path
version: coverage-v1
role: system
used_by: generation with --coverage path
---
Path coverage (basis paths)
- For each method you test, count its independent paths: the number of decisions plus one (cyclomatic complexity). Count each case of a switch and each && or || as a decision.
- Write one test method for each independent path. In its comment, describe the path by the outcome of each decision, for example // path: x < 0 false, y > 10 true.
- If no input can follow a path, skip it and say why in a comment.
