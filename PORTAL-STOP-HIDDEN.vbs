' Silent elevated stop for the input portal. Releases everything, turns the
' monitor back on (via the portal), kills leftovers and removes the firewall rule.
Dim fso, root, args
Set fso = CreateObject("Scripting.FileSystemObject")
root = fso.GetParentFolderName(WScript.ScriptFullName)
args = "-NoProfile -ExecutionPolicy Bypass -File """ & root & "\lib\portal-stop.ps1"""
CreateObject("Shell.Application").ShellExecute "powershell.exe", args, root, "runas", 0
