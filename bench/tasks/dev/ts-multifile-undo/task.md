# Undo and redo in the note editor

The note editor (`src/editor.ts`) needs undo and redo, and the history must survive saving and loading a note
(`src/storage.ts`). Add to `Editor`:

```ts
undo(): boolean;          // false if there is nothing to undo
redo(): boolean;          // false if there is nothing to redo
get canUndo(): boolean;
get canRedo(): boolean;
```

Rules:

- Every change of the text is one undo step: `type`, `backspace` and `replace`. Calls that change nothing (typing an
  empty string, backspace at position 0) are no step. `moveTo` is no step.
- `undo` restores the text and puts the cursor where it was before the step. `redo` applies the step again and puts
  the cursor where it was after the step.
- Typing is grouped: a `type` call joins the previous step if that step was also a `type`, the new text is inserted
  exactly where the previous one ended, the new text contains no line break (`\n`), and less than 1000 ms have passed
  since the previous `type` (measured with the editor's clock `now`). Consecutive `backspace` calls are grouped the
  same way (each one deletes the character before where the previous one ended, less than 1000 ms apart). Any other
  call between them (`moveTo`, `replace`, `undo`, `redo`, or the other kind of edit) ends the group.
- A new step after an undo discards the steps that could be redone.
- The history keeps at most 100 steps; when there are more, the oldest ones are dropped.
- `save` stores the history as well, so that `undo` and `redo` work after `load` exactly as before saving (a group that
  was still open is closed by saving and loading). The saved JSON keeps the members `text` and `cursor` and gets
  `"version": 2`. Notes saved by the old version (without `version`) must still load; they have no history.
- `load` throws an `Error` with the message `unsupported note version N` (N is the saved version) for any other
  version.
- Notes are sometimes edited by hand. If the saved history does not fit the saved text (undoing or redoing a step would
  not give back what that step changed), `load` keeps the text and cursor but starts with an empty history.

Keep the existing methods and their behaviour, and keep the classes in their files. Tests run with
`tsc -p . && node --test`; the tests in `tests/` must keep passing.
