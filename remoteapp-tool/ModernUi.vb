Imports System.Drawing
Imports System.Windows.Forms

''' <summary>
''' Shared look for the settings windows: colors, fonts and the "setting card" layout
''' (title + description on the left, control on the right).
''' </summary>
Module ModernUi

    Public ReadOnly Accent As Color = Color.FromArgb(0, 103, 192)
    Public ReadOnly WindowBack As Color = Color.FromArgb(243, 243, 243)
    Public ReadOnly CardBack As Color = Color.White
    Public ReadOnly CardBorder As Color = Color.FromArgb(229, 229, 229)
    Public ReadOnly TextPrimary As Color = Color.FromArgb(27, 27, 27)
    Public ReadOnly TextSecondary As Color = Color.FromArgb(96, 96, 96)
    Public ReadOnly ModifiedMark As Color = Color.FromArgb(0, 103, 192)

    Private _scale As Single = 0

    ''' <summary>Pixels scaled to the screen DPI (fonts are in points and grow with the DPI, so sizes must too).</summary>
    Public Function Px(value As Integer) As Integer
        If _scale = 0 Then
            Try
                Using g = Graphics.FromHwnd(IntPtr.Zero)
                    _scale = Math.Max(1.0F, g.DpiX / 96.0F)
                End Using
            Catch
                _scale = 1
            End Try
        End If
        Return CInt(Math.Round(value * _scale))
    End Function

    Public Function UiFont(size As Single, Optional style As FontStyle = FontStyle.Regular) As Font
        Dim family = "Segoe UI"
        Using test As New Font(family, size)
            If test.Name <> family Then family = SystemFonts.MessageBoxFont.FontFamily.Name
        End Using
        Return New Font(family, size, style, GraphicsUnit.Point)
    End Function

    ''' <summary>
    ''' White card with a thin border: title and description on the left,
    ''' an editor control on the right (vertically centered). The height follows the description.
    ''' </summary>
    Public Class Card
        Inherits Panel

        Public TitleLabel As Label
        Public DescLabel As Label
        Public Editor As Control
        Private _modified As Boolean
        Private _layingOut As Boolean

        Public Sub New()
            BackColor = CardBack
            Padding = New Padding(Px(16), Px(10), Px(16), Px(10))
            Margin = New Padding(Px(0), Px(0), Px(0), Px(4))
            DoubleBuffered = True
            Height = Px(60)
        End Sub

        ''' <summary>Shows an accent bar on the left when the setting differs from its default.</summary>
        Public Property Modified As Boolean
            Get
                Return _modified
            End Get
            Set(value As Boolean)
                If _modified <> value Then
                    _modified = value
                    Invalidate()
                End If
            End Set
        End Property

        Protected Overrides Sub OnLayout(levent As LayoutEventArgs)
            MyBase.OnLayout(levent)
            If _layingOut OrElse TitleLabel Is Nothing Then Return
            _layingOut = True
            Try
                Dim right = Width - Padding.Right
                Dim textRight = right
                If Editor IsNot Nothing Then textRight = right - Editor.Width - Px(24)
                Dim textWidth = Math.Max(Px(120), textRight - Padding.Left)

                Dim titleHeight = TextRenderer.MeasureText("Ag", TitleLabel.Font).Height + Px(2)
                Dim top = Px(10)
                TitleLabel.SetBounds(Padding.Left, top, textWidth, titleHeight)
                Dim descHeight = 0
                If DescLabel.Text <> "" Then
                    descHeight = TextRenderer.MeasureText(DescLabel.Text, DescLabel.Font, New Size(textWidth, 10000), TextFormatFlags.WordBreak).Height + Px(2)
                End If
                DescLabel.SetBounds(Padding.Left, top + titleHeight, textWidth, descHeight)

                Dim editorHeight = If(Editor Is Nothing, 0, Editor.Height + Px(20))
                Dim wanted = Math.Max(Math.Max(Px(60), editorHeight), top + titleHeight + descHeight + Px(12))
                If Height <> wanted Then Height = wanted
                If Editor IsNot Nothing Then
                    Editor.Location = New Point(right - Editor.Width, (Height - Editor.Height) \ 2)
                End If
            Finally
                _layingOut = False
            End Try
        End Sub

        Protected Overrides Sub OnResize(eventargs As EventArgs)
            MyBase.OnResize(eventargs)
            PerformLayout()
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Using p As New Pen(CardBorder)
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1)
            End Using
            If _modified Then
                Using b As New SolidBrush(ModifiedMark)
                    e.Graphics.FillRectangle(b, 0, 0, 4, Height)
                End Using
            End If
        End Sub
    End Class

    ''' <summary>
    ''' Builds a card: title and description on the left, the given control on the right.
    ''' </summary>
    Public Function MakeSettingCard(title As String, description As String, editor As Control, Optional note As String = "") As Card
        Dim descText = description
        If note <> "" Then descText &= If(descText = "", "", "  ") & note

        Dim card As New Card
        card.TitleLabel = New Label With {.Text = title, .Font = UiFont(10), .ForeColor = TextPrimary, .AutoSize = False, .AutoEllipsis = True, .BackColor = CardBack}
        card.DescLabel = New Label With {.Text = descText, .Font = UiFont(8.5), .ForeColor = TextSecondary, .AutoSize = False, .BackColor = CardBack}
        editor.Font = UiFont(9)
        If TypeOf editor Is CheckBox Then
            ' Size the switch from its font so "On"/"Off" is never cut off
            Dim textSize = TextRenderer.MeasureText("Off", editor.Font)
            editor.Size = New Size(Math.Max(Px(70), textSize.Width + Px(30)), textSize.Height + Px(12))
        Else
            editor.Width = Px(220)
        End If
        card.Editor = editor
        card.Controls.Add(card.TitleLabel)
        card.Controls.Add(card.DescLabel)
        card.Controls.Add(editor)

        Dim tip As New ToolTip With {.AutoPopDelay = 15000}
        tip.SetToolTip(card.TitleLabel, title & If(descText <> "", vbCrLf & descText, ""))

        Return card
    End Function

    ''' <summary>Section heading used between groups of cards.</summary>
    Public Function MakeSectionHeader(text As String) As Label
        Return New Label With {
            .Text = text,
            .Font = UiFont(10, FontStyle.Bold),
            .ForeColor = TextPrimary,
            .AutoSize = False,
            .Height = TextRenderer.MeasureText("Ag", UiFont(10, FontStyle.Bold)).Height + Px(14),
            .TextAlign = ContentAlignment.BottomLeft,
            .Margin = New Padding(Px(0), Px(6), Px(0), Px(4))
        }
    End Function

    ''' <summary>A switch-like checkbox (text shows the current state).</summary>
    Public Function MakeToggle() As CheckBox
        Dim cb As New CheckBox With {
            .Appearance = Appearance.Button,
            .FlatStyle = FlatStyle.Flat,
            .Width = Px(70),
            .Height = Px(28),
            .TextAlign = ContentAlignment.MiddleCenter,
            .Cursor = Cursors.Hand
        }
        cb.FlatAppearance.BorderColor = CardBorder
        AddHandler cb.CheckedChanged, Sub(s, e) StyleToggle(cb)
        StyleToggle(cb)
        Return cb
    End Function

    Private Sub StyleToggle(cb As CheckBox)
        If cb.Checked Then
            cb.Text = "On"
            cb.BackColor = Accent
            cb.ForeColor = Color.White
            cb.FlatAppearance.BorderColor = Accent
            cb.FlatAppearance.CheckedBackColor = Accent
        Else
            cb.Text = "Off"
            cb.BackColor = Color.White
            cb.ForeColor = TextPrimary
            cb.FlatAppearance.BorderColor = Color.FromArgb(160, 160, 160)
        End If
    End Sub

    Public Function MakeButton(text As String, Optional primary As Boolean = False) As Button
        Dim b As New Button With {
            .Text = text,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiFont(9),
            .Height = TextRenderer.MeasureText("Ag", UiFont(9)).Height + Px(16),
            .Width = Math.Max(Px(96), TextRenderer.MeasureText(text, UiFont(9)).Width + Px(28)),
            .Cursor = Cursors.Hand,
            .Margin = New Padding(Px(8), Px(0), Px(0), Px(0))
        }
        If primary Then
            b.BackColor = Accent
            b.ForeColor = Color.White
            b.FlatAppearance.BorderColor = Accent
        Else
            b.BackColor = Color.White
            b.ForeColor = TextPrimary
            b.FlatAppearance.BorderColor = Color.FromArgb(200, 200, 200)
        End If
        Return b
    End Function

    ''' <summary>Header strip with a title and a subtitle.</summary>
    Public Function MakeHeader(title As String, subtitle As String) As Panel
        Dim titleFont = UiFont(15, FontStyle.Bold)
        Dim subFont = UiFont(9)
        Dim titleHeight = TextRenderer.MeasureText("Ag", titleFont).Height + Px(4)
        Dim subHeight = TextRenderer.MeasureText("Ag", subFont).Height + Px(4)
        Dim header As New Panel With {.Dock = DockStyle.Top, .Height = Px(14) + titleHeight + subHeight + Px(8), .BackColor = WindowBack, .Padding = New Padding(Px(24), Px(14), Px(24), Px(0))}
        Dim sub1 As New Label With {.Text = subtitle, .Font = subFont, .ForeColor = TextSecondary, .Dock = DockStyle.Top, .Height = subHeight}
        Dim t As New Label With {.Text = title, .Font = titleFont, .ForeColor = TextPrimary, .Dock = DockStyle.Top, .Height = titleHeight}
        header.Controls.Add(sub1)
        header.Controls.Add(t)
        Return header
    End Function

End Module
