Public Class RemoteAppCollection

    Inherits System.Collections.CollectionBase

    Public Sub Add(RemoteApp As RemoteApp)
        List.Add(RemoteApp)
    End Sub

    Public Sub Remove(RemoteApp As RemoteApp)
        List.Remove(RemoteApp)
    End Sub
End Class

Public Class RemoteApp

    Public Name As String
    Public FullName As String
    Public Path As String
    Public VPath As String
    Public IconPath As String
    Public IconIndex As Integer = 0
    Public CommandLine As String = ""
    Public CommandLineOption As Integer = 1
    Public TSWA As Boolean = False
    Public FileTypeAssociations As FileTypeAssociationCollection

End Class

Public Class FileTypeAssociation
    Public Extension As String
    Public IconPath As String
    Public IconIndex As String
End Class

Public Class FileTypeAssociationCollection
    Inherits System.Collections.CollectionBase

    Public Sub Add(FileTypeAssociation As FileTypeAssociation)
        List.Add(FileTypeAssociation)
    End Sub

    Public Sub Remove(FileTypeAssociation As FileTypeAssociation)
        List.Remove(FileTypeAssociation)
    End Sub

    Public Function GetFlatFileTypes() As String
        GetFlatFileTypes = ""
        If List.Count > 0 Then
            For Each listItem As FileTypeAssociation In List
                GetFlatFileTypes += ",." & listItem.Extension
            Next
            GetFlatFileTypes = GetFlatFileTypes.Substring(1)
        End If
    End Function
End Class

Public Class IconSelection
    Public IconPath As String
    Public IconIndex As String
End Class


Public Class SystemRemoteApps
    Public Const DefaultRegistryPath As String = "SOFTWARE\Microsoft\Windows NT\CurrentVersion\Terminal Server\TSAppAllowList\Applications"

    Private Legacy32bit As Boolean = False
    Private RegistryPath As String
    Private BaseKey As Microsoft.Win32.RegistryKey
    Private BaseKeyWrite As Microsoft.Win32.RegistryKey

    Public Sub New()
        Me.New(DefaultRegistryPath)
    End Sub

    ' Works on the applications under another HKLM key. Used by the tests.
    Public Sub New(registryPath As String)
        Me.RegistryPath = registryPath
        BaseKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(registryPath)
        BaseKeyWrite = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(registryPath, True)
    End Sub

    ' The name as it is stored: without spaces around it.
    Public Shared Function NormalizeName(name As String) As String
        If name Is Nothing Then Return ""
        Return name.Trim()
    End Function

    ' Registry key names ignore case, so "TIA" and "tia" are the same application.
    Public Shared Function SameName(a As String, b As String) As Boolean
        Return String.Equals(NormalizeName(a), NormalizeName(b), StringComparison.OrdinalIgnoreCase)
    End Function

    ' True when an application with this name exists, whatever its letter case.
    Public Function AppExists(name As String) As Boolean
        Using key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(RegistryPath)
            If key Is Nothing Then Return False
            For Each existing As String In key.GetSubKeyNames()
                If SameName(existing, name) Then Return True
            Next
        End Using
        Return False
    End Function

    Public Sub Init()
        Dim RegistryPathCV As String = "SOFTWARE\Microsoft\Windows NT\CurrentVersion\"
        Dim cvKey As Microsoft.Win32.RegistryKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(RegistryPathCV, True)
        Dim tsKey As Microsoft.Win32.RegistryKey = cvKey.CreateSubKey("Terminal Server")
        Dim tsaaKey As Microsoft.Win32.RegistryKey = tsKey.CreateSubKey("TSAppAllowList")
        Dim appKey As Microsoft.Win32.RegistryKey = tsaaKey.CreateSubKey("Applications")
    End Sub

    Public Function GetAll() As RemoteAppCollection

        Dim SystemAppCollection As New RemoteAppCollection

        For Each App As String In BaseKey.GetSubKeyNames
            Dim RemoteApp As New RemoteApp
            RemoteApp = GetApp(App)
            SystemAppCollection.Add(RemoteApp)
        Next

        BaseKey.Close()

        Return SystemAppCollection

    End Function

    Function GetApp(Name As String) As RemoteApp
        Dim App As New RemoteApp

        Dim AppKey As Microsoft.Win32.RegistryKey = BaseKey.OpenSubKey(Name)

        If AppKey Is Nothing Then Return Nothing

        App.Name = Name
        App.FullName = AppKey.GetValue("Name", "")
        App.Path = AppKey.GetValue("Path", "")
        App.VPath = AppKey.GetValue("VPath", "")
        App.CommandLine = AppKey.GetValue("RequiredCommandLine", "")
        App.CommandLineOption = AppKey.GetValue("CommandLineSetting", "1")
        App.IconPath = AppKey.GetValue("IconPath", "")
        App.IconIndex = AppKey.GetValue("IconIndex", 0)
        App.TSWA = AppKey.GetValue("ShowInTSWA", 0)

        Dim FTAKey As Microsoft.Win32.RegistryKey = AppKey.OpenSubKey("Filetypes")
        If Not FTAKey Is Nothing Then
            Dim FTACol As New FileTypeAssociationCollection

            For Each FTAValueName As String In FTAKey.GetValueNames
                Dim FTA As New FileTypeAssociation
                FTA.Extension = FTAValueName
                SplitIconValue(Convert.ToString(FTAKey.GetValue(FTAValueName)), FTA.IconPath, FTA.IconIndex)

                FTACol.Add(FTA)

            Next

            App.FileTypeAssociations = FTACol
        End If

        Return App

    End Function

    ' Splits "path,index" at the last comma, because the path may contain commas.
    ' A value without an index gets index 0.
    Public Shared Sub SplitIconValue(value As String, ByRef iconPath As String, ByRef iconIndex As String)
        If value Is Nothing Then value = ""
        Dim comma = value.LastIndexOf(","c)
        Dim index As Integer
        If comma >= 0 AndAlso Integer.TryParse(value.Substring(comma + 1).Trim(), index) Then
            iconPath = value.Substring(0, comma)
            iconIndex = index.ToString()
        Else
            iconPath = value
            iconIndex = "0"
        End If
    End Sub

    Public Sub SaveApp(RemoteApp As RemoteApp)
        RemoteApp.Name = NormalizeName(RemoteApp.Name)
        ' A blank name would write the values into the Applications key itself
        If RemoteApp.Name = "" Then Throw New ArgumentException("The RemoteApp name must not be blank.")

        BaseKeyWrite.CreateSubKey(RemoteApp.Name)

        Dim AppKey As Microsoft.Win32.RegistryKey = BaseKey.OpenSubKey(RemoteApp.Name, True)

        AppKey.SetValue("Name", RemoteApp.FullName, Microsoft.Win32.RegistryValueKind.String)

        AppKey.SetValue("Path", RemoteApp.Path, Microsoft.Win32.RegistryValueKind.String)
        AppKey.SetValue("VPath", RemoteApp.VPath, Microsoft.Win32.RegistryValueKind.String)
        AppKey.SetValue("RequiredCommandLine", RemoteApp.CommandLine, Microsoft.Win32.RegistryValueKind.String)
        AppKey.SetValue("CommandLineSetting", RemoteApp.CommandLineOption, Microsoft.Win32.RegistryValueKind.DWord)
        AppKey.SetValue("IconPath", RemoteApp.IconPath, Microsoft.Win32.RegistryValueKind.String)
        AppKey.SetValue("IconIndex", RemoteApp.IconIndex, Microsoft.Win32.RegistryValueKind.DWord)
        AppKey.SetValue("ShowInTSWA", RemoteApp.TSWA, Microsoft.Win32.RegistryValueKind.DWord)

        If Not RemoteApp.FileTypeAssociations Is Nothing Then
            If Not AppKey.OpenSubKey("Filetypes") Is Nothing Then AppKey.DeleteSubKeyTree("Filetypes")
            AppKey.CreateSubKey("Filetypes")
            Dim FTAKey = AppKey.OpenSubKey("Filetypes", True)
            For Each fta As FileTypeAssociation In RemoteApp.FileTypeAssociations
                FTAKey.SetValue(fta.Extension, fta.IconPath & "," & fta.IconIndex.ToString, Microsoft.Win32.RegistryValueKind.String)
            Next
        End If

    End Sub

    Public Sub DuplicateApp(Name As String)
        Dim NewApp = GetApp(Name)

        Dim NewName = NewApp.Name

        While AppExists(NewName)
            NewName = NewName & " copy"
        End While

        NewApp.Name = NewName

        SaveApp(NewApp)
    End Sub

    Public Sub RenameApp(RemoteAppOldName As String, RemoteAppNewName As String)
        Dim App As New RemoteApp
        Dim SystemApps As New SystemRemoteApps(RegistryPath)

        RemoteAppNewName = NormalizeName(RemoteAppNewName)
        If RemoteAppNewName = "" Then Throw New ArgumentException("The RemoteApp name must not be blank.")

        App = SystemApps.GetApp(RemoteAppOldName)
        If App Is Nothing Then Throw New ArgumentException("RemoteApp not found: " & RemoteAppOldName)
        App.Name = RemoteAppNewName

        If SameName(RemoteAppOldName, RemoteAppNewName) Then
            ' Only the letter case changes: the key is the same one, so it is replaced
            DeleteApp(RemoteAppOldName)
            SaveApp(App)
        Else
            If AppExists(RemoteAppNewName) Then Throw New InvalidOperationException("A RemoteApp with the same name already exists: " & RemoteAppNewName)
            ' The new entry is written first, so a failure leaves the old one in place
            SaveApp(App)
            DeleteApp(RemoteAppOldName)
        End If
    End Sub

    Public Sub DeleteApp(Name As String)
        BaseKeyWrite.DeleteSubKeyTree(Name)
    End Sub

    Public Property WoW6432Node As Boolean
        Get
            Return Legacy32bit
        End Get
        Set(value As Boolean)
            Legacy32bit = value
            Dim PathStart As String = "SOFTWARE"
            If Legacy32bit = True Then PathStart = "SOFTWARE\Wow6432Node"
            RegistryPath = PathStart & "\Microsoft\Windows NT\CurrentVersion\Terminal Server\TSAppAllowList\Applications"
        End Set
    End Property

End Class