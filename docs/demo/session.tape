# Terminal recording of a Werkbank session (task 6.2), made with VHS (https://github.com/charmbracelet/vhs).
# Run from the root of the Werkbank repository after building it, with the workspace prepared as described in
# docs/usage.md ("Aufnahme"): vhs docs/demo/session.tape
# The model answers differently each time; if it asks for approval in another order, record again.

Output "docs/demo/session.gif"

Set Shell "powershell"
Set FontSize 15
Set Width 1280
Set Height 860
Set Padding 16
Set Framerate 15
Set TypingSpeed 35ms
Set PlaybackSpeed 1.5

Hide
Type "$repo = (Get-Location).Path; function prompt { '> ' }; $env:WERKBANK_LLM_BACKEND = 'claude-code'; function werkbank { & (Join-Path $repo 'src\Werkbank.Cli\bin\Debug\net10.0\werkbank.exe') @args }; Set-Location 'C:\demo\rappen'; Clear-Host"
Enter
Sleep 2s
Show

Type "werkbank --workspace ."
Sleep 500ms
Enter
Wait+Screen@60s /Netzwerk in der Sandbox erlauben/
Sleep 1.5s
Enter
Wait+Line@60s /werkbank ›/
Sleep 1s

Type "Invoices are sometimes 5 Rappen too low: 3 pencils at CHF 0.675 should cost 2.05, not 2.00. Fix the rounding in invoice.py (change only that file), then run pytest once."
Sleep 1s
Enter

# First approval: an edit of invoice.py, with a preview of the change. Allow for the session, which covers
# further edits of this one file.
Wait+Line@300s /Ablehnen mit Begründung/
Sleep 3s
Down
Sleep 700ms
Enter

# Second approval: pytest in the sandbox. Allow once.
Wait+Line@300s /Ablehnen mit Begründung/
Sleep 2s
Enter

Wait+Line@300s /werkbank ›/
Sleep 4s
Type "/cost"
Enter
Sleep 3s
Type "/exit"
Enter
# Back at the shell prompt after the summary of the session.
Wait+Line@60s /^> *$/
Sleep 4s
