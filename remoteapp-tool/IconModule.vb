Imports System.IO
Imports System.Drawing
Imports System.Collections.Generic

Module IconModule

    Public Sub TestIconLib()
        Dim testIcon As New IconLib.MultiIcon
    End Sub

    Public Function IconFromFilePath(filePath As String) As Icon
        Dim result As Icon = Nothing
        Try
            result = Icon.ExtractAssociatedIcon(filePath)
        Catch
        End Try
        Return result
    End Function

    Public Function ExtractToIco(IconSourcePath As String, IconSourceIndex As Integer, IcoDestPath As String) As Boolean
        Dim success = False
        Dim IconLoadError As Boolean = False
        If My.Computer.FileSystem.FileExists(IconSourcePath) = True Then
            Dim mIcon As New IconLib.MultiIcon
            Try
                mIcon.Load(IconSourcePath)
            Catch Ex As Exception
                IconLoadError = True
            End Try

            If Not IconLoadError Then
                Try
                    ' An index outside the icons of the file (also a negative one, which is a resource ID) falls back to the first icon
                    Dim sIcon As IconLib.SingleIcon
                    If IconSourceIndex > 0 AndAlso IconSourceIndex < mIcon.Count Then
                        sIcon = mIcon.Item(IconSourceIndex)
                    Else
                        sIcon = mIcon.FirstOrDefault
                    End If
                    If sIcon IsNot Nothing Then
                        sIcon.Save(IcoDestPath)
                        success = True
                    End If
                Catch Ex As Exception

                End Try
            End If
        End If

        Return success
    End Function

    ' Unicode version, so icon paths with non-ASCII characters work
    Private Declare Unicode Function ExtractIconEx Lib "shell32.dll" Alias "ExtractIconExW" (ByVal lpszFile As String, ByVal nIconIndex As Integer, ByRef phiconLarge As IntPtr, ByRef phiconSmall As IntPtr, ByVal nIcons As Integer) As Integer
    Private Declare Function DestroyIcon Lib "user32.dll" (ByVal hIcon As IntPtr) As Boolean

    Public Function ReturnIcon(ByVal Path As String, ByVal Index As Integer, Optional ByVal small As Boolean = False) As Icon
        Dim bigIcon As IntPtr = IntPtr.Zero
        Dim smallIcon As IntPtr = IntPtr.Zero
        ExtractIconEx(Path, Index, bigIcon, smallIcon, 1)
        If bigIcon = IntPtr.Zero Then
            If smallIcon <> IntPtr.Zero Then DestroyIcon(smallIcon)
            smallIcon = IntPtr.Zero
            ExtractIconEx(Path, 0, bigIcon, smallIcon, 1)
        End If
        If bigIcon <> IntPtr.Zero Then
            Dim chosen As IntPtr = bigIcon
            If small And smallIcon <> IntPtr.Zero Then chosen = smallIcon
            ' Clone so the returned Icon owns its own copy, then free the native handles
            Dim result As Icon = CType(Icon.FromHandle(chosen).Clone(), Icon)
            DestroyIcon(bigIcon)
            If smallIcon <> IntPtr.Zero Then DestroyIcon(smallIcon)
            Return result
        ElseIf Not String.Equals(Path, GetSysDir() & "\user32.dll", StringComparison.OrdinalIgnoreCase) Then
            If smallIcon <> IntPtr.Zero Then DestroyIcon(smallIcon)
            Return ReturnIcon(GetSysDir() & "\user32.dll", 0, small)
        Else
            If smallIcon <> IntPtr.Zero Then DestroyIcon(smallIcon)
            Return SystemIcons.Application
        End If
    End Function

End Module