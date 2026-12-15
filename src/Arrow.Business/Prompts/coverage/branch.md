---
id: coverage.branch
version: coverage-v1
role: system
used_by: generation with --coverage branch
---
Branch (decision) coverage
- Every decision takes each of its outcomes in at least one test method: the true and the false outcome of each if, else if, ? : operator and loop condition, and every case label and the default of each switch.
- A switch case that falls through to the next case without break is its own outcome: test it too.
- If the method catches an exception, test both the path where the exception is thrown and the path where it is not.
