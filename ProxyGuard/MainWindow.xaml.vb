Imports System.Drawing ' 需要引用用于 Icon
Imports System.Windows.Forms
Imports Microsoft.Win32
Imports System.Windows.Threading
Imports System.Diagnostics
Imports System.Windows
Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports System.Collections.Generic
Imports System.Net
Imports System.Net.Sockets

Class MainWindow
    Private WithEvents _notifyIcon As NotifyIcon
    Private _contextMenu As ContextMenuStrip ' 添加菜单变量

    ' 用于通知系统代理设置已更改的 API
    <DllImport("wininet.dll", SetLastError:=True)>
    Private Shared Function InternetSetOption(ByVal hInternet As IntPtr, ByVal dwOption As Integer, ByVal lpBuffer As IntPtr, ByVal dwBufferLength As Integer) As Boolean
    End Function

    Const INTERNET_OPTION_SETTINGS_CHANGED As Integer = 39
    Const INTERNET_OPTION_REFRESH As Integer = 37
    Private _proxyTimer As DispatcherTimer
    Private _lastProxyEnable As Integer = -1 ' 记录上一次代理状态：-1 未知, 0 关闭, 1 开启
    Private ReadOnly _settingsStore As UserSettingsStore
    Private ReadOnly _userSettings As UserSettings
    Private ReadOnly _exemptPorts As New List(Of Integer)()
    Private ReadOnly _recentBlockedPorts As New List(Of Integer)()
    Private Const MaxExemptPortsCount As Integer = 8
    Private Const MaxRecentBlockedPortsCount As Integer = 4

    Public Sub New()
        ' 此调用是设计器所必需特。
        InitializeComponent()

        ' 保护设计模式
        If DesignerProperties.GetIsInDesignMode(New DependencyObject()) Then Return

        _settingsStore = New UserSettingsStore()
        _userSettings = _settingsStore.Load()

        ' 初始化右键菜单
        _contextMenu = New ContextMenuStrip()
        _contextMenu.Items.Add("显示界面", Nothing, AddressOf ShowWindow_Click)
        _contextMenu.Items.Add("-") ' 分隔线
        _contextMenu.Items.Add("退出应用", Nothing, AddressOf ExitApp_Click)

        ' 初始化托盘图标
        _notifyIcon = New NotifyIcon()

        Try
            Dim iconPath As String = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Gemini_Generated_Image_d1afwed1afwed1af.ico")
            _notifyIcon.Icon = New System.Drawing.Icon(iconPath)
        Catch ex As Exception
            Debug.WriteLine("托盘图标加载失败: " & ex.Message)
            _notifyIcon.Icon = SystemIcons.Application
        End Try

        _notifyIcon.ContextMenuStrip = _contextMenu ' 绑定菜单
        _notifyIcon.Visible = True
        _notifyIcon.Text = "ProxyGuard 代理防御"

        ' 初始化 UI 输入框
        InputInterval.Text = _userSettings.ProxyCheckIntervalSeconds.ToString()
        ChkAutoStart.IsChecked = _userSettings.AutoStart
        LoadExemptPorts(_userSettings.ExemptPorts)
        LoadRecentBlockedPorts(_userSettings.RecentBlockedPorts)

        ' 启动代理检测
        InitProxyTimer()
    End Sub

    ''' <summary>
    ''' 初始化检测定时器，设置为 5 秒间隔
    ''' </summary>
    Private Sub InitProxyTimer()
        _proxyTimer = New DispatcherTimer()
        _proxyTimer.Interval = TimeSpan.FromSeconds(_userSettings.ProxyCheckIntervalSeconds)
        AddHandler _proxyTimer.Tick, AddressOf CheckProxyStatus
        _proxyTimer.Start()
        
        ' 立即执行一次初始检查
        CheckProxyStatus(Nothing, Nothing)
    End Sub

    ''' <summary>
    ''' 启动时默认隐藏到托盘
    ''' </summary>
    Private Sub MainWindow_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        If DesignerProperties.GetIsInDesignMode(Me) Then Return
        
        ' 直接使用默认行为：启动即隐藏
        Me.WindowState = WindowState.Minimized
        Me.Hide()
    End Sub

    ''' <summary>
    ''' 仅保存必要的配置
    ''' </summary>
    Private Sub SaveUserSettings()
        _settingsStore.Save(_userSettings)
    End Sub

    ''' <summary>
    ''' 从配置字符串加载端口并渲染标签
    ''' </summary>
    Private Sub LoadExemptPorts(rawPorts As String)
        _exemptPorts.Clear()

        For Each part In rawPorts.Split({","c, ";"c, " "c}, StringSplitOptions.RemoveEmptyEntries)
            Dim port As Integer
            If Integer.TryParse(part.Trim(), port) AndAlso IsValidPort(port) AndAlso Not _exemptPorts.Contains(port) Then
                _exemptPorts.Add(port)
            End If
        Next

        RenderExemptPortTags()
    End Sub

    ''' <summary>
    ''' 从配置字符串加载最近屏蔽端口（最近优先，最多 4 个）
    ''' </summary>
    Private Sub LoadRecentBlockedPorts(rawPorts As String)
        _recentBlockedPorts.Clear()

        For Each part In rawPorts.Split({","c, ";"c, " "c}, StringSplitOptions.RemoveEmptyEntries)
            Dim port As Integer
            If Integer.TryParse(part.Trim(), port) AndAlso IsValidPort(port) AndAlso Not _recentBlockedPorts.Contains(port) Then
                _recentBlockedPorts.Add(port)

                If _recentBlockedPorts.Count >= MaxRecentBlockedPortsCount Then
                    Exit For
                End If
            End If
        Next

        RenderRecentBlockedPortTags()
    End Sub

    ''' <summary>
    ''' 重新渲染豁免端口标签
    ''' </summary>
    Private Sub RenderExemptPortTags()
        ExemptPortTagsPanel.Children.Clear()

        For Each port In _exemptPorts
            ExemptPortTagsPanel.Children.Add(CreateExemptPortTag(port))
        Next

        RenderRecentBlockedPortTags()
    End Sub

    ''' <summary>
    ''' 创建单个端口标签（含悬停删除按钮）
    ''' </summary>
    Private Function CreateExemptPortTag(port As Integer) As UIElement
        Dim tagContainer As New System.Windows.Controls.Grid() With {
            .Margin = New Thickness(0, 0, 8, 6)
        }

        Dim badge As New System.Windows.Controls.Border() With {
            .Background = New SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 158, 255)),
            .CornerRadius = New CornerRadius(11),
            .Padding = New Thickness(10, 4, 10, 4)
        }

        badge.Child = New System.Windows.Controls.TextBlock() With {
            .Text = port.ToString(),
            .Foreground = System.Windows.Media.Brushes.White,
            .FontSize = 11,
            .FontWeight = FontWeights.SemiBold,
            .VerticalAlignment = VerticalAlignment.Center
        }

        Dim removeButton As New System.Windows.Controls.Button() With {
            .Content = "−",
            .Tag = port,
            .Style = CType(FindResource("PortTagRemoveButton"), Style),
            .HorizontalAlignment = HorizontalAlignment.Right,
            .VerticalAlignment = VerticalAlignment.Top,
            .Margin = New Thickness(0, -4, -4, 0),
            .Visibility = Visibility.Collapsed
        }

        AddHandler removeButton.Click, AddressOf BtnRemoveExemptPort_Click
        AddHandler tagContainer.MouseEnter, Sub(sender, e) removeButton.Visibility = Visibility.Visible
        AddHandler tagContainer.MouseLeave, Sub(sender, e) removeButton.Visibility = Visibility.Collapsed

        tagContainer.Children.Add(badge)
        tagContainer.Children.Add(removeButton)

        Return tagContainer
    End Function

    ''' <summary>
    ''' 创建最近屏蔽端口标签（含悬停添加按钮）
    ''' </summary>
    Private Function CreateRecentBlockedPortTag(port As Integer) As UIElement
        Dim tagContainer As New System.Windows.Controls.Grid() With {
            .Margin = New Thickness(0, 0, 8, 6)
        }

        Dim badge As New System.Windows.Controls.Border() With {
            .Background = New SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 108, 108)),
            .CornerRadius = New CornerRadius(11),
            .Padding = New Thickness(10, 4, 10, 4)
        }

        badge.Child = New System.Windows.Controls.TextBlock() With {
            .Text = port.ToString(),
            .Foreground = System.Windows.Media.Brushes.White,
            .FontSize = 11,
            .FontWeight = FontWeights.SemiBold,
            .VerticalAlignment = VerticalAlignment.Center
        }

        Dim addButton As New System.Windows.Controls.Button() With {
            .Content = "+",
            .Tag = port,
            .Style = CType(FindResource("PortTagAddButton"), Style),
            .HorizontalAlignment = HorizontalAlignment.Right,
            .VerticalAlignment = VerticalAlignment.Top,
            .Margin = New Thickness(0, -4, -4, 0),
            .Visibility = Visibility.Collapsed,
            .ToolTip = "添加到豁免端口"
        }

        AddHandler addButton.Click, AddressOf BtnAddRecentBlockedPortToExempt_Click
        AddHandler tagContainer.MouseEnter, Sub(sender, e) addButton.Visibility = Visibility.Visible
        AddHandler tagContainer.MouseLeave, Sub(sender, e) addButton.Visibility = Visibility.Collapsed

        tagContainer.Children.Add(badge)
        tagContainer.Children.Add(addButton)

        Return tagContainer
    End Function

    ''' <summary>
    ''' 重新渲染最近屏蔽端口标签（与豁免端口互斥显示）
    ''' </summary>
    Private Sub RenderRecentBlockedPortTags()
        RecentBlockedPortTagsPanel.Children.Clear()

        For Each port In _recentBlockedPorts
            If _exemptPorts.Contains(port) Then
                Continue For
            End If

            RecentBlockedPortTagsPanel.Children.Add(CreateRecentBlockedPortTag(port))
        Next
    End Sub

    ''' <summary>
    ''' 记录最近屏蔽端口（最近优先，最多 4 个）
    ''' </summary>
    Private Sub TrackRecentBlockedPort(port As Integer)
        If Not IsValidPort(port) Then Return

        Dim beforeSetting As String = BuildRecentBlockedPortsSetting()

        _recentBlockedPorts.Remove(port)
        _recentBlockedPorts.Insert(0, port)

        If _recentBlockedPorts.Count > MaxRecentBlockedPortsCount Then
            _recentBlockedPorts.RemoveRange(MaxRecentBlockedPortsCount, _recentBlockedPorts.Count - MaxRecentBlockedPortsCount)
        End If

        RenderRecentBlockedPortTags()

        Dim afterSetting As String = BuildRecentBlockedPortsSetting()
        If beforeSetting <> afterSetting Then
            SaveRecentBlockedPortsToSettings()
        End If
    End Sub

    ''' <summary>
    ''' 统一添加豁免端口（含校验与上限，添加后立即保存并尝试自动开启代理）
    ''' </summary>
    Private Function TryAddExemptPort(port As Integer, Optional sourceDescription As String = "") As Boolean
        If Not IsValidPort(port) Then
            ShowFeedback("错误：端口号必须为 1-65535 的整数", True)
            Return False
        End If

        If _exemptPorts.Contains(port) Then
            ShowFeedback("该端口已存在", True)
            Return False
        End If

        If _exemptPorts.Count >= MaxExemptPortsCount Then
            ShowFeedback($"错误：豁免端口最多只能添加 {MaxExemptPortsCount} 个", True)
            Return False
        End If

        _exemptPorts.Add(port)
        RenderExemptPortTags()

        ' 立即持久化豁免端口，确保检测循环能读到最新列表
        _userSettings.ExemptPorts = BuildExemptPortsSetting()
        SaveUserSettings()

        Dim suffix As String = If(String.IsNullOrWhiteSpace(sourceDescription), "", $"（来源：{sourceDescription}）")
        ShowFeedback($"已添加豁免端口 {port}{suffix}")

        ' 尝试自动激活代理（异步避免卡UI）
        Task.Run(Sub() TryActivateProxyForPort(port))

        Return True
    End Function
    
    ''' <summary>
    ''' 在添加豁免端口时，如果当前系统代理未生效，且该端口处于监听状态，
    ''' 自动将该端口及本地IP作为代理服务器，并在绕过代理列表中添加本地IP和局域网IP，使代理生效
    ''' </summary>
    Private Sub TryActivateProxyForPort(port As Integer)
        ' 读取系统代理状态
        Const RegistryPath As String = "Software\Microsoft\Windows\CurrentVersion\Internet Settings"
        Try
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(RegistryPath, True)
                If key Is Nothing Then Return

                Dim proxyEnable As Integer = CInt(key.GetValue("ProxyEnable", 0))

                If proxyEnable = 1 Then
                    ' 代理已启用，不处理
                    Return
                End If

                ' 检查端口是否监听
                If Not IsPortListening(port) Then Return

                ' 构造代理服务器字符串，例如 "127.0.0.1:port"
                Dim proxyServerValue = $"127.0.0.1:{port}"

                ' 构造绕过代理列表：
                '   127.*         回环地址
                '   10.*          A 类私有网段
                '   172.16-31.*   B 类私有网段
                '   192.168.*     C 类私有网段
                '   <local>       让 Windows 自动绕过所有本地 Intranet 地址（对应界面上的勾选项）
                Dim bypassServerValue As String = "127.*;10.*;172.16.*;172.17.*;172.18.*;172.19.*;172.20.*;172.21.*;172.22.*;172.23.*;172.24.*;172.25.*;172.26.*;172.27.*;172.28.*;172.29.*;172.30.*;172.31.*;192.168.*;<local>"

                ' 设置注册表启用代理
                key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord)
                key.SetValue("ProxyServer", proxyServerValue, RegistryValueKind.String)
                key.SetValue("ProxyOverride", bypassServerValue, RegistryValueKind.String)

                ' 通知系统代理设置已更改
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0)
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0)

                ' UI 操作必须在 UI 线程上执行
                Dim capturedProxyServer = proxyServerValue
                Dim capturedBypass = bypassServerValue
                Dim capturedPort = port

                Dispatcher.BeginInvoke(Sub()
                    ‘TxtStatus.Text = $"● 已自动启用代理端口 {capturedPort}，绕过本地与局域网IP"
                    ’TxtStatus.Foreground = New SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 158, 255))
                    ‘TxtInfo.Text = $"代理服务器: {capturedProxyServer}  代理绕过: {capturedBypass}"
                    TxtUpdateTime.Text = $"最后更新: {DateTime.Now:HH:mm:ss}"

                    _notifyIcon.ShowBalloonTip(3000, "代理已启用", $"端口 {capturedPort} 已设置为代理端口，本地及局域网绕过代理。", ToolTipIcon.Info)
                End Sub)
            End Using
        Catch ex As Exception
            Debug.WriteLine("自动启用代理失败: " & ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' 端口是否有效（1-65535）
    ''' </summary>
    Private Function IsValidPort(port As Integer) As Boolean
        Return port >= 1 AndAlso port <= 65535
    End Function

    ''' <summary>
    ''' 把端口集合序列化为配置字符串
    ''' </summary>
    Private Function BuildExemptPortsSetting() As String
        Return String.Join(",", _exemptPorts)
    End Function

    ''' <summary>
    ''' 把最近屏蔽端口集合序列化为配置字符串
    ''' </summary>
    Private Function BuildRecentBlockedPortsSetting() As String
        Return String.Join(",", _recentBlockedPorts)
    End Function

    ''' <summary>
    ''' 仅保存最近屏蔽端口（独立自动保存，不影响其他需手动保存项）
    ''' </summary>
    Private Sub SaveRecentBlockedPortsToSettings()
        _userSettings.RecentBlockedPorts = BuildRecentBlockedPortsSetting()
        SaveUserSettings()
    End Sub

    ''' <summary>
    ''' 定时检测系统代理状态及详细信息
    ''' </summary>
    Private Sub CheckProxyStatus(sender As Object, e As EventArgs)
        Try
            ' 注册表路径：Internet 设置
            Const RegistryPath As String = "Software\Microsoft\Windows\CurrentVersion\Internet Settings"
            
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(RegistryPath, True)
                If key IsNot Nothing Then
                    ' 获取代理是否启用 (1 表示开启，0 表示关闭)
                    Dim proxyEnable As Integer = CInt(key.GetValue("ProxyEnable", 0))
                    ' 获取代理服务器地址和端口 (格式通常为 127.0.0.1:7890)
                    Dim proxyServer As String = TryCast(key.GetValue("ProxyServer", ""), String)

                    ' 解析当前端口
                    Dim currentPort As String = ""
                    If Not String.IsNullOrEmpty(proxyServer) AndAlso proxyServer.Contains(":") Then
                        currentPort = proxyServer.Split(":"c).Last()
                    End If

                    ' 更新 UI 状态
                    If proxyEnable = 1 Then
                        ' --- 豁免检测逻辑 ---
                        Dim isExempt As Boolean = False
                        If Not String.IsNullOrEmpty(currentPort) AndAlso Not String.IsNullOrEmpty(_userSettings.ExemptPorts) Then
                            Dim exemptList = _userSettings.ExemptPorts.Split({","c, ";"c, " "c}, StringSplitOptions.RemoveEmptyEntries)
                            If exemptList.Contains(currentPort) Then
                                isExempt = True
                            End If
                        End If

                        If isExempt Then
                            ' 读取完整代理信息
                            Dim proxyOverride As String = TryCast(key.GetValue("ProxyOverride", ""), String)

                            TxtStatus.Text = "● 系统代理监控中: 豁免中"
                            TxtStatus.Foreground = New SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 158, 255))

                            TxtInfo.Text = $"代理服务器:  {If(String.IsNullOrEmpty(proxyServer), "未知", proxyServer)}" 

                            If Not String.IsNullOrEmpty(proxyOverride) Then
                                Dim fullBypassText As String = $"绕过列表:    {proxyOverride}"

                                ' 按分号拆分条目，每行最多显示若干个，超过3行截断
'                                Dim entries = proxyOverride.Split(";"c)
'                                Dim lineLimit As Integer = 3
'                                Dim charsPerLine As Integer = 55 ' 约等于控件宽度能容纳的字符数（12px字体）
'                                Dim lines As New List(Of String)
'                                Dim currentLine As New System.Text.StringBuilder("绕过列表:    ")
'
'                                For Each entry In entries
'                                    Dim token = entry.Trim()
'                                    If String.IsNullOrEmpty(token) Then Continue For
'
'                                    If currentLine.Length + token.Length + 1 > charsPerLine Then
'                                        lines.Add(currentLine.ToString())
'                                        currentLine = New System.Text.StringBuilder(token & ";")
'                                    Else
'                                        currentLine.Append(token & ";")
'                                    End If
'                                Next
'                                If currentLine.Length > 0 Then lines.Add(currentLine.ToString().TrimEnd(";"c))
'
'                                Dim isTruncated As Boolean = lines.Count > lineLimit
'                                Dim displayLines = lines.Take(lineLimit).ToList()
'                                If isTruncated Then
'                                    displayLines(lineLimit - 1) = displayLines(lineLimit - 1).TrimEnd(";"c) & "..."
'                                End If

'                                TxtBypass.Text = String.Join(Environment.NewLine, displayLines)
'                                TxtBypass.ToolTip = If(isTruncated, fullBypassText, Nothing)
                                TxtBypass.Text = fullBypassText
                                BypassBorder.ToolTip = fullBypassText
                                BypassBorder.Visibility = Visibility.Visible
                            Else
                                BypassBorder.Visibility = Visibility.Collapsed
                            End If
                        Else
                            ' 执行关闭操作
                            key.SetValue("ProxyEnable", 0)
                            InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0)
                            InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0)

                            TxtStatus.Text = "● 系统代理已强制关闭"
                            TxtStatus.Foreground = New SolidColorBrush(System.Windows.Media.Color.FromRgb(230, 162, 60))
                            TxtInfo.Text = $"已拦截端口: {If(String.IsNullOrEmpty(currentPort), "未知", currentPort)}"

                            Dim blockedPort As Integer
                            If Integer.TryParse(currentPort, blockedPort) Then
                                TrackRecentBlockedPort(blockedPort)
                            End If
                            BypassBorder.Visibility = Visibility.Collapsed
                            ' 仅针对非豁免端口弹窗
                            _notifyIcon.ShowBalloonTip(3000, "安全提醒", $"检测到代理端口 {currentPort} 已自动关闭", ToolTipIcon.Warning)
                        End If
                    Else
                        TxtStatus.Text = "● 系统代理监控中: 已关闭"
                        TxtStatus.Foreground = New SolidColorBrush(System.Windows.Media.Color.FromRgb(103, 194, 58))
                        TxtInfo.Text = "当前系统环境安全"
                        BypassBorder.Visibility = Visibility.Collapsed
                    End If

                    ' 更新上一次记录的状态
                    _lastProxyEnable = proxyEnable
                    TxtUpdateTime.Text = $"最后更新: {DateTime.Now:HH:mm:ss}"
                End If
            End Using
        Catch ex As Exception
            TxtStatus.Text = "检测出错"
            TxtInfo.Text = ex.Message
        End Try
    End Sub

    ''' <summary>
    ''' 确认按钮：保存检测间隔与开机启动（豁免端口已实时保存，此处仍统一保存一次），保存后最小化到托盘
    ''' </summary>
    Private Sub BtnSave_Click(sender As Object, e As RoutedEventArgs)
        ApplyAndSaveIntervalAndAutoStart()

        ' 保存后最小化窗口到托盘
        Me.WindowState = WindowState.Minimized
        Me.Hide()
    End Sub

    ''' <summary>
    ''' 添加豁免端口
    ''' </summary>
    Private Sub BtnAddExemptPort_Click(sender As Object, e As RoutedEventArgs)
        Dim input As String = Microsoft.VisualBasic.Interaction.InputBox("请输入豁免端口号（1-65535）", "添加豁免端口", "")
        If String.IsNullOrWhiteSpace(input) Then Return

        Dim port As Integer
        If Not Integer.TryParse(input.Trim(), port) Then
            ShowFeedback("错误：端口号必须为 1-65535 的整数", True)
            Return
        End If

        TryAddExemptPort(port, "手动添加")
    End Sub

    ''' <summary>
    ''' 从最近屏蔽端口添加到豁免端口
    ''' </summary>
    Private Sub BtnAddRecentBlockedPortToExempt_Click(sender As Object, e As RoutedEventArgs)
        Dim btn As System.Windows.Controls.Button = TryCast(sender, System.Windows.Controls.Button)
        If btn Is Nothing OrElse btn.Tag Is Nothing Then Return

        Dim port As Integer = CInt(btn.Tag)
        TryAddExemptPort(port, "最近屏蔽")
    End Sub

    ''' <summary>
    ''' 删除豁免端口，删除后立即保存
    ''' </summary>
    Private Sub BtnRemoveExemptPort_Click(sender As Object, e As RoutedEventArgs)
        Dim btn As System.Windows.Controls.Button = TryCast(sender, System.Windows.Controls.Button)
        If btn Is Nothing OrElse btn.Tag Is Nothing Then Return

        Dim port As Integer = CInt(btn.Tag)
        If _exemptPorts.Remove(port) Then
            RenderExemptPortTags()

            ' 立即持久化
            _userSettings.ExemptPorts = BuildExemptPortsSetting()
            SaveUserSettings()

            ShowFeedback($"已移除豁免端口 {port}")
        End If
    End Sub
    
    ''' <summary>
    ''' 检测间隔输入框失去焦点时自动保存
    ''' </summary>
    Private Sub InputInterval_LostFocus(sender As Object, e As RoutedEventArgs) Handles InputInterval.LostFocus
        ApplyAndSaveIntervalAndAutoStart()
    End Sub
    
    ''' <summary>
    ''' 检测间隔输入框按下回车时自动保存
    ''' </summary>
    Private Sub InputInterval_KeyDown(sender As Object, e As System.Windows.Input.KeyEventArgs) Handles InputInterval.KeyDown
        If e.Key = System.Windows.Input.Key.Enter Then
            ApplyAndSaveIntervalAndAutoStart()
        End If
    End Sub
    
    ''' <summary>
    ''' 开机启动复选框变化时立即保存并应用
    ''' </summary>
    Private Sub ChkAutoStart_Changed(sender As Object, e As RoutedEventArgs) Handles ChkAutoStart.Checked, ChkAutoStart.Unchecked
        Dim autoStart As Boolean = ChkAutoStart.IsChecked.GetValueOrDefault()
        _userSettings.AutoStart = autoStart
        SetAutoStart(autoStart)
        SaveUserSettings()
    End Sub
    
    ''' <summary>
    ''' 应用并保存检测间隔与开机启动设置
    ''' </summary>
    Private Sub ApplyAndSaveIntervalAndAutoStart()
        If _exemptPorts.Count > MaxExemptPortsCount Then
            ShowFeedback($"错误：豁免端口最多只能添加 {MaxExemptPortsCount} 个", True)
            Return
        End If

        Dim interval As Integer
        If Integer.TryParse(InputInterval.Text, interval) AndAlso interval > 0 Then
            _userSettings.ProxyCheckIntervalSeconds = interval
            _userSettings.ExemptPorts = BuildExemptPortsSetting()
            _userSettings.AutoStart = ChkAutoStart.IsChecked.GetValueOrDefault()

            ' 更新定时器
            _proxyTimer.Stop()
            _proxyTimer.Interval = TimeSpan.FromSeconds(interval)
            _proxyTimer.Start()

            SetAutoStart(_userSettings.AutoStart)
            SaveUserSettings()

            ShowFeedback("配置已保存")
        Else
            ShowFeedback("错误：请输入有效的间隔时间", True)
        End If
    End Sub

    ''' <summary>
    ''' 修改开机启动注册表项
    ''' </summary>
    Private Sub SetAutoStart(enable As Boolean)
        Try
            Const RunKeyPath As String = "Software\Microsoft\Windows\CurrentVersion\Run"
            Dim appName As String = "ProxyGuard"
            Dim appPath As String = Process.GetCurrentProcess().MainModule.FileName

            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, True)
                If enable Then
                    key.SetValue(appName, $"""{appPath}""")
                Else
                    If key.GetValue(appName) IsNot Nothing Then
                        key.DeleteValue(appName)
                    End If
                End If
            End Using
        Catch ex As Exception
            Debug.WriteLine("设置自动启动失败: " & ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' 在 UI 上显示操作反馈
    ''' </summary>
    Private Async Sub ShowFeedback(message As String, Optional isError As Boolean = False)
        TxtSaveFeedback.Text = message
        TxtSaveFeedback.Foreground = If(isError, System.Windows.Media.Brushes.Red, New SolidColorBrush(System.Windows.Media.Color.FromRgb(103, 194, 58)))
        TxtSaveFeedback.Visibility = Visibility.Visible
        
        ' 3秒后自动消失
        Await System.Threading.Tasks.Task.Delay(3000)
        TxtSaveFeedback.Visibility = Visibility.Hidden
    End Sub

    ''' <summary>
    ''' 菜单：显示主窗体
    ''' </summary>
    Private Sub ShowWindow_Click(sender As Object, e As EventArgs)
        Show()
        WindowState = WindowState.Normal
        Activate()
    End Sub

    ''' <summary>
    ''' 菜单：彻底退出应用
    ''' </summary>
    Private Sub ExitApp_Click(sender As Object, e As EventArgs)
        _notifyIcon.Visible = False
        _notifyIcon.Dispose()
        System.Windows.Application.Current.Shutdown()
    End Sub

    ''' <summary>
    ''' 处理托盘图标的双击事件
    ''' </summary>
    Private Sub _notifyIcon_MouseDoubleClick(sender As Object, e As MouseEventArgs) Handles _notifyIcon.MouseDoubleClick
        ShowWindow_Click(Nothing, Nothing)
    End Sub

    ''' <summary>
    ''' 窗口关闭时，保存配置并释放资源
    ''' </summary>
    Protected Overrides Sub OnClosed(e As EventArgs)
        SaveUserSettings() ' 只会保存 ProxyCheckIntervalSeconds
        _notifyIcon.Dispose()
        MyBase.OnClosed(e)
    End Sub

    ''' <summary>
    ''' 点击右上角关闭按钮时，隐藏窗口而不是退出
    ''' </summary>
    Protected Overrides Sub OnClosing(e As System.ComponentModel.CancelEventArgs)
        e.Cancel = True
        Me.Hide()
        MyBase.OnClosing(e)
    End Sub
    
    ''' <summary>
    ''' 检测端口是否处于监听状态
    ''' </summary>
    Private Function IsPortListening(port As Integer) As Boolean
        Try
            Using socket As New Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
                Dim endpoint As New IPEndPoint(IPAddress.Loopback, port)
                socket.Connect(endpoint)
                ' 如果 Connect 不抛异常，则表示该端口正在被监听
                Return True
            End Using
        Catch ex As SocketException
            Return False
        Catch ex As Exception
            Return False
        End Try
    End Function
    
    ''' <summary>
    ''' 获取本机所有本地 IPv4 地址（不含回环地址）
    ''' </summary>
    Private Function GetLocalIPv4Addresses() As List(Of String)
        Dim ips As New List(Of String)
        Dim hostName As String = Dns.GetHostName()
        Dim hostEntry = Dns.GetHostEntry(hostName)

        For Each ip In hostEntry.AddressList
            If ip.AddressFamily = AddressFamily.InterNetwork AndAlso Not IPAddress.IsLoopback(ip) Then
                ips.Add(ip.ToString())
            End If
        Next
        Return ips
    End Function
End Class
