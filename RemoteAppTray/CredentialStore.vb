Imports System.Runtime.InteropServices

''' <summary>
''' Saved Remote Desktop credentials in Windows Credential Manager (TERMSRV/&lt;host&gt;),
''' the same entries that "cmdkey /generic:TERMSRV/host" creates. mstsc uses them
''' instead of asking for user name and password.
''' </summary>
Module CredentialStore

    Private Const CRED_TYPE_GENERIC As Integer = 1
    Private Const CRED_PERSIST_LOCAL_MACHINE As Integer = 2

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure CREDENTIAL
        Public Flags As Integer
        Public Type As Integer
        Public TargetName As String
        Public Comment As String
        Public LastWritten As Long
        Public CredentialBlobSize As Integer
        Public CredentialBlob As IntPtr
        Public Persist As Integer
        Public AttributeCount As Integer
        Public Attributes As IntPtr
        Public TargetAlias As String
        Public UserName As String
    End Structure

    <DllImport("advapi32.dll", EntryPoint:="CredWriteW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function CredWrite(ByRef credential As CREDENTIAL, flags As Integer) As Boolean
    End Function

    <DllImport("advapi32.dll", EntryPoint:="CredDeleteW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function CredDelete(target As String, type As Integer, flags As Integer) As Boolean
    End Function

    <DllImport("advapi32.dll", EntryPoint:="CredReadW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function CredRead(target As String, type As Integer, flags As Integer, ByRef credential As IntPtr) As Boolean
    End Function

    <DllImport("advapi32.dll")>
    Private Sub CredFree(buffer As IntPtr)
    End Sub

    Private Function TargetFor(host As String) As String
        Return "TERMSRV/" & host
    End Function

    Public Sub Save(host As String, userName As String, password As String)
        Dim blob = Marshal.StringToCoTaskMemUni(password)
        Try
            Dim c As New CREDENTIAL With {
                .Type = CRED_TYPE_GENERIC,
                .TargetName = TargetFor(host),
                .UserName = userName,
                .CredentialBlob = blob,
                .CredentialBlobSize = password.Length * 2,
                .Persist = CRED_PERSIST_LOCAL_MACHINE,
                .Comment = "Saved by RemoteApp Tray"
            }
            If Not CredWrite(c, 0) Then
                Throw New ComponentModel.Win32Exception(Marshal.GetLastWin32Error())
            End If
        Finally
            Marshal.ZeroFreeCoTaskMemUnicode(blob)
        End Try
    End Sub

    Public Sub Delete(host As String)
        CredDelete(TargetFor(host), CRED_TYPE_GENERIC, 0)
    End Sub

    ''' <summary>Reads the saved user name and password for the host; False when there are none.</summary>
    Public Function Read(host As String, ByRef userName As String, ByRef password As String) As Boolean
        Dim ptr As IntPtr
        If Not CredRead(TargetFor(host), CRED_TYPE_GENERIC, 0, ptr) Then Return False
        Try
            Dim c = CType(Marshal.PtrToStructure(ptr, GetType(CREDENTIAL)), CREDENTIAL)
            userName = If(c.UserName, "")
            password = If(c.CredentialBlob = IntPtr.Zero OrElse c.CredentialBlobSize <= 0, "", Marshal.PtrToStringUni(c.CredentialBlob, c.CredentialBlobSize \ 2))
            Return True
        Finally
            CredFree(ptr)
        End Try
    End Function

    ''' <summary>Returns the saved user name for the host, or Nothing when there is none.</summary>
    Public Function SavedUser(host As String) As String
        Dim ptr As IntPtr
        If Not CredRead(TargetFor(host), CRED_TYPE_GENERIC, 0, ptr) Then Return Nothing
        Try
            Dim c = CType(Marshal.PtrToStructure(ptr, GetType(CREDENTIAL)), CREDENTIAL)
            Return If(c.UserName, "")
        Finally
            CredFree(ptr)
        End Try
    End Function

End Module
