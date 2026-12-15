---
id: coverage.repair
version: coverage-v1
role: system
used_by: repair rounds of a run with --coverage, after repair/system.md
placeholders: coverage_criteria
---
Coverage to keep
The test class was written to meet these coverage criteria: {{coverage_criteria}}. While you repair it, keep the test methods that serve these criteria. Fix a failing test method instead of deleting it, and do not remove test methods that already pass. Delete a test method only if it cannot be fixed, and keep the comments that say which items each test method covers.
