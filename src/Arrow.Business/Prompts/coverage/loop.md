---
id: coverage.loop
version: coverage-v1
role: system
used_by: generation with --coverage loop
---
Loop coverage
- For each loop (for, for-each, while, do-while, and loops over a stream), test zero iterations if the loop allows it, exactly one iteration, two iterations, and a typical number of iterations. If the loop has a known maximum, also test one less than the maximum and the maximum.
- If the loop can stop early with break, return, continue or an exception, test that case too.
- For a recursive method, test the base case, one recursive step, and a deeper recursion.
- Never choose an input that makes a loop or a recursion run forever or for a very long time.
