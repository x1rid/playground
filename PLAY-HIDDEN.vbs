' Hidden elevated launcher. Double-click = default show, no console window.
' Args are passed through, e.g.  wscript PLAY-HIDDEN.vbs -Show rickroll10
Dim fso, sh, root, args, i
Set fso = CreateObject("Scripting.FileSystemObject")
root = fso.GetParentFolderName(WScript.ScriptFullName)
args = ""
For i = 0 To WScript.Arguments.Count - 1
    args = args & " " & WScript.Arguments(i)
Next
If args = "" Then args = " -Show rickroll10"
Dim cmd
cmd = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & root & "\Playground.ps1""" & args
CreateObject("Shell.Application").ShellExecute "powershell.exe", cmd, root, "runas", 0
