Imports System.IO
Imports System.Text.Json

Public Class UserSettingsStore
    Private Shared ReadOnly SerializerOptions As New JsonSerializerOptions With {
        .WriteIndented = True,
        .PropertyNameCaseInsensitive = True
    }

    Private Const DefaultProxyCheckIntervalSeconds As Integer = 5

    Private ReadOnly _settingsFilePath As String

    Public Sub New()
        Dim settingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ProxyGuard")

        _settingsFilePath = Path.Combine(settingsDirectory, "user-settings.json")
    End Sub

    Public Function Load() As UserSettings
        If Not File.Exists(_settingsFilePath) Then
            Dim defaultSettings = New UserSettings()
            Save(defaultSettings)
            Return defaultSettings
        End If

        Dim json = File.ReadAllText(_settingsFilePath)

        If String.IsNullOrWhiteSpace(json) Then
            Dim defaultSettings = New UserSettings()
            Save(defaultSettings)
            Return defaultSettings
        End If

        Dim settings = JsonSerializer.Deserialize(Of UserSettings)(json, SerializerOptions)

        If settings Is Nothing Then
            Dim defaultSettings = New UserSettings()
            Save(defaultSettings)
            Return defaultSettings
        End If

        Normalize(settings)
        Return settings
    End Function

    Public Sub Save(settings As UserSettings)
        If settings Is Nothing Then
            Throw New ArgumentNullException(NameOf(settings))
        End If

        Normalize(settings)

        Dim directory = Path.GetDirectoryName(_settingsFilePath)

        If String.IsNullOrWhiteSpace(directory) Then
            Throw New InvalidOperationException("无法确定用户设置目录。")
        End If

        If Not System.IO.Directory.Exists(directory) Then
            IO.Directory.CreateDirectory(directory)
        End If

        Dim json = JsonSerializer.Serialize(settings, SerializerOptions)
        File.WriteAllText(_settingsFilePath, json)
    End Sub

    Private Shared Sub Normalize(settings As UserSettings)
        If settings.ProxyCheckIntervalSeconds <= 0 Then
            settings.ProxyCheckIntervalSeconds = DefaultProxyCheckIntervalSeconds
        End If
    End Sub
End Class
