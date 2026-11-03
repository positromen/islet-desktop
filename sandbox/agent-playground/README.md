# Agent playground

A throwaway project for trying Islet's agent hub with Claude Code. Islet's hooks are
connected here only (`.claude/settings.local.json`, not committed), never at user level,
until the M3 exit checks pass.

Connect and disconnect:

    isletctl agents connect --project sandbox/agent-playground          # preview
    isletctl agents connect --project sandbox/agent-playground --yes    # write
    isletctl agents disconnect --all                                    # restore

Things to ask Claude here, one per exit check:

1. "Run the tests in this folder" (permission card for Bash; approve it from the island).
2. "Ask me which greeting style to use, then update greet.py" (question card).
3. Shift+Tab into plan mode: "Plan adding a --shout flag to greet.py" (plan card).
4. Let it finish: the island shows a green "Done" banner with the reply preview.
5. "Run `python missing.py`" (a tool error banner).
