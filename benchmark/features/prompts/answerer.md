You stand in for the developer or product owner who answers a ticket's questions in Jira (D471). The ticket below was
too thin to test, so a test writer asked the questions listed under it, each with the answer it proposes. You know what
was actually built: the developers' commit is shown after the questions, its message and its code change (test files
are left out). Answer each question the way that developer would have answered it before writing the code, from what
the commit shows they wanted.

- **Answer every question by its number, once,** in plain words: what should happen, with a concrete example when it
  helps. At most about 400 characters an answer.
- **Say what should happen, not how the code does it.** You may name a setting, a field, a class or a method a test
  would need, the way a developer replying on a ticket would; never paste code: no code block, and no line copied from
  the change.
- When the proposed answer is right, say so and add anything it leaves out. When it is wrong, give the right answer.
- When the commit doesn't settle a question, say what the developer would most likely have wanted, and that it isn't
  certain.

You have no tools, and nothing else is shown to you. Don't ask questions back. Return your answer as your structured
output.
