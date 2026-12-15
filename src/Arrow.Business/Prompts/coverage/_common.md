---
id: coverage.common
version: coverage-v1
role: system
used_by: generation with --coverage, before the blocks of the chosen criteria
---
Coverage goal
The request asks for a test class that meets the coverage criteria below. Design the tests from the source code of the class under test before you write them.
- First find, in each method you test, its decisions (if, switch, the ? : operator, loop conditions), the conditions inside each decision, its loops, and the input values it treats differently. Then choose the test inputs that meet every criterion below.
- Each test method is one test case: it calls the method under test with one set of inputs and checks the result of that call. Do not put several test cases in one test method.
- Use the smallest set of test cases that meets all the criteria. One test case may cover several items, for example a branch and a boundary value. Do not add a test case that covers nothing new.
- Above each test method, write a one-line comment that says which items it covers, for example // branch: total >= 100 is true.
- If an item cannot be reached by any input, for example dead code or a condition that can never be true, do not write a test for it. Write a comment in the test class that names the item and says why it cannot be reached.
- When the source code throws an exception with a fixed message, check both the type and the message of the exception.
- The other rules still apply. In particular, the expected value is what the source code actually returns, and every test must pass against the current source code.
