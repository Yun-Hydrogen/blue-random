// ============================================================================
// 文件名称: LastResultPresenterTests.cs
// 项目名称: BlueRandom.Tests
// 文件说明: 结果暂留浮窗（LRW）数据呈现与方块磁贴样式的单元测试
// ============================================================================

using System;
using System.Collections.Generic;
using System.Windows.Media;
using BlueRandom.Modules.ConfigProvider;
using BlueRandom.Modules.WindowsManager;
using Xunit;

namespace BlueRandom.Tests;

public class LastResultPresenterTests
{
    [Fact]
    public void BuildRows_SingleStudent_GeneratesFullWidthBlock()
    {
        var students = new List<CalledStudent>
        {
            new() { Name = "砂狼白子", LetterColor = "rainbow" }
        };

        var rows = LastResultPresenter.BuildRows(students, 1.0);

        Assert.Single(rows);
        var row = rows[0];
        Assert.Equal("砂狼白子", row.Name);
        Assert.Equal(LastResultPresenter.ContentWidth, row.BlockWidth);
        Assert.Equal(46, row.BlockHeight);
        Assert.Equal(18, row.FontSize);
    }

    /// <summary>
    /// 多人时所有姓名片必须等宽（不随名字长短伸缩），保证两列整齐贴合。
    /// </summary>
    [Fact]
    public void BuildRows_MultipleStudents_UsesUniformFixedWidth()
    {
        var students = new List<CalledStudent>
        {
            new() { Name = "白子", LetterColor = "rainbow" },
            new() { Name = "阿罗娜", LetterColor = "gold" },
            new() { Name = "早濑优香", LetterColor = "blue" },
            new() { Name = "浅黄无月酱", LetterColor = "gold" }
        };

        var rows = LastResultPresenter.BuildRows(students, 0.8);

        Assert.Equal(4, rows.Count);
        foreach (var row in rows)
        {
            Assert.Equal(LastResultPresenter.MultiColumnBlockWidth, row.BlockWidth);
            Assert.Equal(40, row.BlockHeight);
            Assert.Equal(15.5, row.FontSize);
        }
    }

    /// <summary>
    /// 两列定宽两卡片 + 边距必须不超过内容区宽度，且两侧保留少量呼吸空间。
    /// </summary>
    [Fact]
    public void MultiColumnWidth_FitsTwoColumnsWithBreathingRoom()
    {
        const double itemMargin = 3;   // DataTemplate 中 Margin="3"
        double twoColumns = (LastResultPresenter.MultiColumnBlockWidth + itemMargin * 2) * 2;

        Assert.True(twoColumns <= LastResultPresenter.ContentWidth,
            $"两列总宽 {twoColumns} 不应超过内容区 {LastResultPresenter.ContentWidth}");
        double leftover = LastResultPresenter.ContentWidth - twoColumns;
        Assert.InRange(leftover, 0, 12); // 贴合但不拥挤：两侧合计留白不超过 12
    }

    [Theory]
    [InlineData("rainbow", 0xF6, 0xEE, 0xFF, 0xDF, 0xCA, 0xFF)]
    [InlineData("gold", 0xFF, 0xF9, 0xE6, 0xFF, 0xE1, 0x94)]
    [InlineData("blue", 0xED, 0xF8, 0xFF, 0xBC, 0xE4, 0xFF)]
    public void PaletteFor_GeneratesCorrectLetterColorsAndOpacity(
        string letterColor, byte expBgR, byte expBgG, byte expBgB, byte expBdR, byte expBdG, byte expBdB)
    {
        double opacity = 0.75;
        byte expectedAlpha = (byte)Math.Round(opacity * 255);

        var (bg, border) = LastResultPresenter.PaletteFor(letterColor, opacity);

        var solidBg = Assert.IsType<SolidColorBrush>(bg);
        var solidBd = Assert.IsType<SolidColorBrush>(border);

        Assert.Equal(expectedAlpha, solidBg.Color.A);
        Assert.Equal(expBgR, solidBg.Color.R);
        Assert.Equal(expBgG, solidBg.Color.G);
        Assert.Equal(expBgB, solidBg.Color.B);

        Assert.Equal(expectedAlpha, solidBd.Color.A);
        Assert.Equal(expBdR, solidBd.Color.R);
        Assert.Equal(expBdG, solidBd.Color.G);
        Assert.Equal(expBdB, solidBd.Color.B);
    }
}
