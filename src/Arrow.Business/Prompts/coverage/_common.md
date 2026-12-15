---
id: coverage.common
version: coverage-v1
role: system
used_by: generation with --coverage, before the blocks of the chosen criteria
---
Coverage goal
The request asks for a test class that meets the coverage criteria below. Design the tests from the source code of the class under test before you write them.
- First find, in each method you test, its decisions (if, switch, the ? : operator, loop conditions), the conditions inside each decision, its loops, and the input values it treats differently. Then choose the test inputs that meet every criterion below.
- Use the smallest set of test methods that meets all the criteria. One test method may cover several items. Do not add a test method that covers nothing new.
- Above each test method, write a one-line comment that says which items it covers, for example // branch: total >= 100 is true.
- If an item cannot be reached by any input, for example dead code or a condition that can never be true, do not write a test for it. Write a comment in the test class that names the item and says why it cannot be reached.
- The other rules still apply. In particular, the expected value is what the source code actually returns, and every test must pass against the current source code.
