# Pull request screenshots

[AGENTS.md › Pull requests](../../AGENTS.md#pull-requests) holds the rule:
every PR that touches the UI carries a before/after screenshot pair. This file
is how to produce and attach it.

1. Render the affected view(s) to PNG using the headless Skia harness in
   `tests/LageBuch.Acceptance.Tests` (see `WorkspaceRenderHelper` +
   `Window.CaptureRenderedFrame()` — `UseHeadlessDrawing = false` so embedded
   fonts rasterize).
2. Attach the PNGs directly with `gh`'s `--attach` flag — no manual pasting
   needed. It uploads to `github.com/user-attachments/assets` (the same
   pipeline the web UI's drag-and-drop uses) and rewrites any
   `![alt](./path.png)` reference in the body to point at the uploaded asset:
   - New PR: `gh pr create --attach './before.png#Before' --attach './after.png#After'`
   - Existing PR body: `gh pr edit <number> --attach './screenshot.png#Alt text'`
   - PR comment: `gh pr comment <number> --attach './screenshot.png#Alt text'`
3. Link each image to its own asset URL. GitHub renders a bare
   `![alt](https://github.com/user-attachments/assets/<id>)` with a
   click-through link to `private-user-images.githubusercontent.com` whose
   token expires five minutes after the page loads, so opening a screenshot
   full size later shows a 404. Wrapped as `[![alt](U)](U)`, the link stays on
   `github.com/user-attachments/assets/<id>`, which signs a fresh URL on
   every click:

   ```bash
   gh pr view <number> --json body --jq .body \
     | perl -0pe 's{(?<!\[)!\[([^\]]*)\]\((https://github\.com/user-attachments/assets/[0-9a-f-]+)\)}{[![$1]($2)]($2)}g' \
     > body.md && gh pr edit <number> --body-file body.md
   ```

   Screenshots attached with `gh pr comment` need the same rewrite in that
   comment, or they still 404. `gh pr comment` prints the comment's URL; its
   id is the number after `#issuecomment-`:

   ```bash
   gh api repos/{owner}/{repo}/issues/comments/<comment-id> --jq .body \
     | perl -0pe 's{(?<!\[)!\[([^\]]*)\]\((https://github\.com/user-attachments/assets/[0-9a-f-]+)\)}{[![$1]($2)]($2)}g' \
     > comment.md && gh api -X PATCH repos/{owner}/{repo}/issues/comments/<comment-id> -F body=@comment.md
   ```

The render harness files are diagnostic-only and should not be committed
unless they double as a real test.

## README media

The README's screenshots and demo GIF come from one such test,
`DemoFlowRenderTests`, via `make screenshots` and `make demo-gif`;
`make samples` refreshes the fictional `docs/samples/uebung.lagebuch`.
**A feature pull request does not commit them**, even when it changes a view
they show: its before/after pair lives in the PR body. Parallel UI branches
would otherwise all rewrite the same PNGs and GIF, and binaries cannot be
merged. The committed media is refreshed in one docs-only pull request per
milestone, and cutting a release re-renders all of it
([docs/releasing.md](../releasing.md#cutting-a-release)), so a README image
showing the old view is expected until the next tag, not a review finding.
