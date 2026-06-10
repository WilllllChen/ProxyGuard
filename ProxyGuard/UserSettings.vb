Public Class UserSettings
    ''' <summary>
    ''' 唯一需要保存到硬盘的设置项
    ''' </summary>
    Public Property ProxyCheckIntervalSeconds As Integer = 5

    ''' <summary>
    ''' 豁免端口，多个端口用逗号分隔，例如 "8888,7890"
    ''' </summary>
    Public Property ExemptPorts As String = ""

    ''' <summary>
    ''' 是否随系统启动
    ''' </summary>
    Public Property AutoStart As Boolean = False

    ''' <summary>
    ''' 最近屏蔽端口（最近优先，最多 4 个），多个端口用逗号分隔
    ''' </summary>
    Public Property RecentBlockedPorts As String = ""
End Class
