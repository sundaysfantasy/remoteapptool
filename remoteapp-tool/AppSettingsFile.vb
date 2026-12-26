Imports System.Collections.Specialized
Imports System.Configuration
Imports System.IO
Imports System.Xml.Linq

''' <summary>
''' The settings of RemoteApp Tool, in one file per user that does not depend on the
''' folder or the version of the program: %APPDATA%\RemoteApp Tool\settings.xml.
''' (The .NET user.config file is kept per exe path and per version.)
''' </summary>
Public Module AppSettingsFile

    ''' <summary>Name of the settings section in the user.config files of earlier versions.</summary>
    Public Const LegacySectionName As String = "RemoteApp_Tool.My.MySettings"

    Public Property FilePath As String = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemoteApp Tool"), "settings.xml")

    ''' <summary>Folder under which .NET keeps the user.config files (company\program\version).</summary>
    Public Property LegacyRoot As String = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)

    ''' <summary>
    ''' The saved values by setting name. The first time (no file yet) the values come
    ''' from the newest user.config of an earlier version, and the file is created.
    ''' </summary>
    Public Function Load() As Dictionary(Of String, String)
        If File.Exists(FilePath) Then
            Try
                Return ReadFile(FilePath)
            Catch ex As Exception
                ' Unreadable file: keep it aside and continue with the defaults
                Try
                    File.Copy(FilePath, FilePath & ".bad", True)
                Catch
                End Try
                Return New Dictionary(Of String, String)
            End Try
        End If

        Dim values = ImportLegacy()
        Try
            Save(values)
        Catch
        End Try
        Return values
    End Function

    Public Function ReadFile(fileName As String) As Dictionary(Of String, String)
        Dim values As New Dictionary(Of String, String)
        Dim doc = XDocument.Load(fileName)
        For Each item In doc.Root.Elements("setting")
            Dim name = item.Attribute("name")
            If name IsNot Nothing Then values(name.Value) = item.Value
        Next
        Return values
    End Function

    ''' <summary>Writes the file through a temporary one, so a failed write keeps the old file.</summary>
    Public Sub Save(values As Dictionary(Of String, String))
        Dim root As New XElement("settings")
        For Each pair In values
            root.Add(New XElement("setting", New XAttribute("name", pair.Key), pair.Value))
        Next
        Dim folder = Path.GetDirectoryName(FilePath)
        If Not Directory.Exists(folder) Then Directory.CreateDirectory(folder)
        Dim temp = FilePath & ".tmp"
        Dim doc As New XDocument(root)
        doc.Save(temp)
        If File.Exists(FilePath) Then
            File.Replace(temp, FilePath, Nothing)
        Else
            File.Move(temp, FilePath)
        End If
    End Sub

    ''' <summary>
    ''' Values of the newest user.config of an earlier version, or an empty set.
    ''' The default RDP option list of those versions is not carried over, so the
    ''' recommended options apply.
    ''' </summary>
    Public Function ImportLegacy() As Dictionary(Of String, String)
        Dim values As New Dictionary(Of String, String)
        Try
            Dim legacyFile = FindLegacyUserConfig(LegacyRoot)
            If legacyFile IsNot Nothing Then values = ReadLegacyUserConfig(legacyFile)
        Catch
            values = New Dictionary(Of String, String)
        End Try
        If values.ContainsKey("SavedRDPOptions") AndAlso RdpOptionsStore.IsLegacyDefault(values("SavedRDPOptions")) Then
            values.Remove("SavedRDPOptions")
        End If
        Return values
    End Function

    ''' <summary>
    ''' The most recently written user.config with the settings section of RemoteApp Tool,
    ''' among root\(company)\RemoteApp*\(version)\user.config. Nothing when there is none.
    ''' </summary>
    Public Function FindLegacyUserConfig(root As String) As String
        Dim best As String = Nothing
        Dim bestTime As Date = Date.MinValue
        If String.IsNullOrEmpty(root) OrElse Not Directory.Exists(root) Then Return Nothing
        For Each company In SafeDirectories(root, "*")
            For Each program In SafeDirectories(company, "RemoteApp*")
                For Each version In SafeDirectories(program, "*")
                    Dim candidate = Path.Combine(version, "user.config")
                    Try
                        If Not File.Exists(candidate) Then Continue For
                        If ReadLegacyUserConfig(candidate).Count = 0 Then Continue For
                        Dim written = File.GetLastWriteTimeUtc(candidate)
                        If best Is Nothing OrElse written > bestTime Then
                            best = candidate
                            bestTime = written
                        End If
                    Catch
                    End Try
                Next
            Next
        Next
        Return best
    End Function

    Private Function SafeDirectories(folder As String, pattern As String) As String()
        Try
            Return Directory.GetDirectories(folder, pattern)
        Catch
            Return New String() {}
        End Try
    End Function

    Public Function ReadLegacyUserConfig(fileName As String) As Dictionary(Of String, String)
        Dim values As New Dictionary(Of String, String)
        Dim doc = XDocument.Load(fileName)
        For Each section In doc.Descendants(LegacySectionName)
            For Each item In section.Elements("setting")
                Dim name = item.Attribute("name")
                Dim value = item.Element("value")
                If name IsNot Nothing AndAlso value IsNot Nothing Then values(name.Value) = value.Value
            Next
        Next
        Return values
    End Function

End Module

''' <summary>Settings provider that keeps My.Settings in the file of AppSettingsFile.</summary>
Public Class FixedFileSettingsProvider
    Inherits SettingsProvider

    Private Shared ReadOnly FileLock As New Object

    Public Overrides Property ApplicationName As String
        Get
            Return "RemoteApp Tool"
        End Get
        Set(value As String)
        End Set
    End Property

    Public Overrides Sub Initialize(name As String, config As NameValueCollection)
        If String.IsNullOrEmpty(name) Then name = "FixedFileSettingsProvider"
        MyBase.Initialize(name, config)
    End Sub

    Public Overrides Function GetPropertyValues(context As SettingsContext, collection As SettingsPropertyCollection) As SettingsPropertyValueCollection
        Dim result As New SettingsPropertyValueCollection
        SyncLock FileLock
            Dim saved = AppSettingsFile.Load()
            For Each prop As SettingsProperty In collection
                Dim value As New SettingsPropertyValue(prop)
                If saved.ContainsKey(prop.Name) Then
                    value.SerializedValue = saved(prop.Name)
                ElseIf prop.DefaultValue IsNot Nothing Then
                    value.SerializedValue = prop.DefaultValue
                End If
                value.IsDirty = False
                result.Add(value)
            Next
        End SyncLock
        Return result
    End Function

    Public Overrides Sub SetPropertyValues(context As SettingsContext, collection As SettingsPropertyValueCollection)
        SyncLock FileLock
            Dim saved = AppSettingsFile.Load()
            For Each value As SettingsPropertyValue In collection
                ' Values never changed stay out of the file, so they follow the defaults of later versions
                If value.IsDirty OrElse saved.ContainsKey(value.Name) Then
                    saved(value.Name) = Convert.ToString(value.SerializedValue, Globalization.CultureInfo.InvariantCulture)
                End If
            Next
            AppSettingsFile.Save(saved)
        End SyncLock
    End Sub

End Class

Namespace My
    <SettingsProvider(GetType(FixedFileSettingsProvider))>
    Partial Friend NotInheritable Class MySettings
    End Class
End Namespace
