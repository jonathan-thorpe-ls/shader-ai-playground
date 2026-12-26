#!/usr/bin/env python3
"""Unity's unsaved-changes dialogs, for agents (Unity/AGENTS.md, "Unsaved-changes dialogs"). macOS.

  python3 Unity/dialogs.py prepare   before a run: saves windows with unsaved changes, closes graph windows
  python3 Unity/dialogs.py status    says whether a dialog blocks the Editor
  python3 Unity/dialogs.py save      answers it with Save; the files it names are copied first
  python3 Unity/dialogs.py discard   answers it with Discard or Don't Save

save and discard press a button only in the Editor that has this project open, and only in a dialog that
asks about unsaved changes. They need the Accessibility permission of macOS for the app the agent runs in.
"""
import datetime, os, re, shutil, subprocess, sys, time

PROJECT = os.path.dirname(os.path.realpath(__file__))
CLI = os.path.expanduser('~/.unity/bin/unity')
ANSWERS = {'save': ['Save'], 'discard': ['Discard', "Don't Save", 'Don’t Save', 'Discard Changes']}

PREPARE = '''var said = new System.Text.StringBuilder();
foreach (var w in UnityEngine.Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>()) {
  string title = w.titleContent.text; bool graph = false;
  for (var t = w.GetType(); t != null; t = t.BaseType) if ((t.Namespace ?? "").StartsWith("Unity.GraphToolkit")) graph = true;
  if (w.hasUnsavedChanges) { w.SaveChanges(); said.Append("saved " + title + (w.hasUnsavedChanges ? " (STILL UNSAVED)" : "") + "; "); }
  if (graph && !w.hasUnsavedChanges) { w.Close(); said.Append("closed " + title + "; "); }
}
return "PREPARED " + said;'''

PRESS = '''on run argv
  set thePid to (item 1 of argv) as integer
  tell application "System Events"
    set p to first process whose unix id is thePid
    repeat with w in windows of p
      repeat with i from 2 to count of argv
        set wanted to item i of argv
        if exists (first button of w whose name is wanted) then
          click (first button of w whose name is wanted)
          return "pressed " & wanted
        end if
      end repeat
      if exists sheet 1 of w then
        repeat with i from 2 to count of argv
          set wanted to item i of argv
          if exists (first button of sheet 1 of w whose name is wanted) then
            click (first button of sheet 1 of w whose name is wanted)
            return "pressed " & wanted
          end if
        end repeat
      end if
    end repeat
  end tell
  return "no such button"
end run'''


def cli(*args):
    try:
        r = subprocess.run([CLI, 'command', *args], cwd=PROJECT, capture_output=True, text=True, timeout=30)
        return r.stdout + r.stderr
    except subprocess.TimeoutExpired:
        return 'TIMEOUT'


def dialog():
    """The text of the dialog that blocks the Editor, or None."""
    text = cli('editor', 'status', '--json')
    return text if 'modal dialog' in text or 'BLOCKED_BY_DIALOG' in text else None


def editor():
    """The process id of the one Editor that has this project open."""
    found = []
    for line in subprocess.run(['ps', '-axo', 'pid=,command='], capture_output=True, text=True).stdout.splitlines():
        m = re.match(r'\s*(\d+)\s+\S*/Unity\.app/Contents/MacOS/Unity\s.*-projectpath\s+(.+?)(?:\s+-\w.*)?$', line, re.I)
        if m and os.path.realpath(m[2]).rstrip('/') == PROJECT and '-batchmode' not in line.lower(): found.append(int(m[1]))
    if len(found) != 1: sys.exit(f'REFUSED: {len(found)} Editors have {PROJECT} open')
    return found[0]


def answer(how):
    text = dialog()
    if not text: print('no dialog'); return
    print(text.strip()[:900])
    if not re.search(r'unsaved|have not been saved|save (these|the) changes|have been modified', text, re.I):
        sys.exit('REFUSED: this dialog does not ask about unsaved changes')
    pid = editor()
    if how == 'save':
        folder = os.path.join(PROJECT, 'Logs', 'DialogCopies', datetime.datetime.now().strftime('%Y%m%d-%H%M%S'))
        for name in sorted(set(re.findall(r'^\s*((?:Assets|Packages)/.+?\.\w+)\s*$', text, re.M))):
            path = os.path.join(PROJECT, name)
            if not os.path.isfile(path): continue
            os.makedirs(os.path.dirname(os.path.join(folder, name)), exist_ok=True)
            shutil.copy2(path, os.path.join(folder, name)); print('copied', name, 'to', folder)
    r = subprocess.run(['osascript', '-', str(pid), *ANSWERS[how]], input=PRESS, capture_output=True, text=True)
    print((r.stdout + r.stderr).strip())
    if r.returncode: sys.exit('NOT ANSWERED: does the app this runs in have Accessibility in Privacy & Security?')
    time.sleep(3)
    if dialog(): sys.exit('STILL BLOCKED: the dialog, or another one, is open')
    print('answered; see what changed with git diff')


if __name__ == '__main__':
    what = sys.argv[1] if len(sys.argv) == 2 else ''
    if what == 'status': print(dialog() or 'no dialog')
    elif what == 'prepare':
        said = cli('script', 'eval', '--code', PREPARE); print(said.strip())
        if 'PREPARED' not in said or 'STILL UNSAVED' in said: sys.exit(1)
    elif what in ANSWERS: answer(what)
    else: sys.exit(__doc__)
