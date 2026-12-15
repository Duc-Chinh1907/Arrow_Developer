---
id: coverage.condition
version: coverage-v1
role: system
used_by: generation with --coverage condition
---
Condition coverage
- In each decision made of several conditions joined by && or ||, every single condition is true in at least one test method and false in at least one test method.
- Java stops evaluating && and || as soon as the result is known. Choose the inputs so that the condition you want to test is actually evaluated: for a && b, a must be true for b to be evaluated; for a || b, a must be false.
