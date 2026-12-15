---
id: coverage.mcdc
version: coverage-v1
role: system
used_by: generation with --coverage mcdc
---
Modified condition/decision coverage (MC/DC)
- For each decision made of two or more conditions, show that each condition on its own changes the outcome of the decision. For every condition, write a pair of test methods in which only that condition changes value, the other conditions keep the same values, and the outcome of the decision changes.
- Pairs may share test methods. Use the smallest set of tests, usually the number of conditions plus one.
- Every decision also takes both outcomes, true and false.
- In the comment above each test method, write the values of the conditions and the outcome, for example // MC/DC: x<4=T, flag=F, y>9=T -> true.
- Before you finish, check every condition of every decision: name its pair in a comment at the top of the test class, for example // MC/DC pair for flag: flagOnAtThree / flagOffAtThree. If a condition has no pair yet, add the test method that completes it. A condition that appears twice, such as flag in (flag && x < 4) || (!flag && y > 9), needs a pair in which only flag changes, so both tests use the same values of x and y.
