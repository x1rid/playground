' Silent launcher for the input portal. No console window, works from any folder.
' Double-click the "Input Portal" desktop shortcut.
' Uses the pre-approved scheduled task (no UAC prompt) when installed; otherwise
' lib\portal-launch.ps1 falls back to a single UAC elevation.
Dim fso, root, args
Set fso = CreateObject("Scripting.FileSystemObject")
root = fso.GetParentFolderName(WScript.ScriptFullName)
args = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & root & "\lib\portal-launch.ps1"""
CreateObject("Shell.Application").ShellExecute "powershell.exe", args, root, "open", 0
