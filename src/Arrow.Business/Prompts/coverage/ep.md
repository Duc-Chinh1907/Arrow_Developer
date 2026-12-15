---
id: coverage.ep
version: coverage-v1
role: system
used_by: generation with --coverage ep
---
Equivalence partitioning
- Split the possible values of each input into classes that the source code treats the same way. Inputs are the parameters, the fields the method reads, and the local variables the method computes from them, for example a total that is compared with a threshold.
- Find both valid classes and invalid classes. An invalid class holds values the method rejects, for example by throwing an exception or returning an error value.
- Test one representative value from each class. Put each invalid class in its own test method, so that one invalid value does not hide another.
