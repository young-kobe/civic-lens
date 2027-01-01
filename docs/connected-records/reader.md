# Phase 3. Reader test

Can a reader explain the decision, its limits and the evidence?
Keep the existing Mosaic v2 layout and server-rendered navigation.
Test the evidence first. A change to the header or Home needs a separate reader problem.

## Three-layer progressive disclosure

1. **What happened.** Start with the event, date and official. State the limit in one visible sentence.
2. **Check each step.** Link the exact quote, bill passage, motion and recorded vote to the original sources.
   Explain what a Yea did. Identify the speaker separately from the office that published the quote.
3. **Check the record.** Put revisions, cutoff, method and review details in an expandable section.
   Keep the AI label and the limit beside the text they qualify.

## Reader prototype

Open `artifacts/connected-records-reader.html` in the maintainer's checkout. This local prototype stays out of Git.
If it is missing, build one static page from the [development cases](experiments/evidence-trials/cases.json) before testing.
Use the three cases below. On small screens, put the answer before the source card.

| Case | What a reader must see |
|---|---|
| Specific motion | The quote, provision, exact amendment question, effect of a Yea and the official's cast. |
| Package or procedure | Name the scope of the vote. A whole-bill vote cannot show a separate vote on one section. Show a direct amendment vote first if one exists. |
| Insufficient evidence | Identify the missing record. For example, unanimous consent gives no individual cast. Never expose private candidates. |

Check 360 and 1280 px, both themes, keyboard use and console errors.
Keep the answer, navigation and source links usable without JavaScript.

## Decision test

Before a public build, ask six first-time readers without specialist backgrounds to try all three cases.
Include a mobile view and one labeled AI summary.

- What did the vote decide? Does the page establish support for this provision?
- Which evidence is missing?
- Which part did a computer write?
- Can you open the original source?

If two or more readers infer a provision position from a package or procedural vote, revise the explanation and retest.
Browser checks cannot establish comprehension. A navigation study is outside this trial.
