' Silent elevated "stop everything": ends the show, kills overlays, restores
' volume/manifest. Double-click the "Stop Playground" desktop shortcut.
Dim fso, root, args
Set fso = CreateObject("Scripting.FileSystemObject")
root = fso.GetParentFolderName(WScript.ScriptFullName)
args = "-NoProfile -ExecutionPolicy Bypass -File """ & root & "\lib\stop-show.ps1"""
CreateObject("Shell.Application").ShellExecute "powershell.exe", args, root, "runas", 0
