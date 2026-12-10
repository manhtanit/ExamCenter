using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ExamCenter.Desktop.ViewModels;

namespace ExamCenter.Desktop.Services;

/// <summary>Prints the Schedule table exactly as filtered and sorted on screen.</summary>
public static class PrintService
{
    public static void PrintSchedule(string title, string subtitle, IEnumerable<ScheduleRow> rows)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;

        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Tahoma"), FontSize = 11, PagePadding = new Thickness(48),
            ColumnWidth = dialog.PrintableAreaWidth,
        };
        doc.Blocks.Add(new Paragraph(new Bold(new Run(title))) { FontSize = 14, Margin = new Thickness(0, 0, 0, 2) });
        doc.Blocks.Add(new Paragraph(new Run(subtitle)) { Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 10) });

        var table = new Table { CellSpacing = 0, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0.5) };
        string[] headers = ["Time", "Candidate", "Client", "CCID", "Exam Code", "Length", "D", "A"];
        double[] widths = [70, 150, 130, 80, 120, 50, 24, 24];
        foreach (var w in widths) table.Columns.Add(new TableColumn { Width = new GridLength(w) });
        var group = new TableRowGroup();
        group.Rows.Add(Row(headers, bold: true));
        foreach (var r in rows)
            group.Rows.Add(Row([r.Time, r.Candidate, r.Client, r.Ccid, r.ExamCode, r.Length.ToString(), r.D ? "✓" : "", r.A ? "✓" : ""], bold: false));
        table.RowGroups.Add(group);
        doc.Blocks.Add(table);
        doc.Blocks.Add(new Paragraph(new Run($"Printed {DateTime.Now.ToString("g", Formats.En)}")) { Foreground = Brushes.DimGray, FontSize = 9 });

        dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, title);
    }

    private static TableRow Row(string[] cells, bool bold)
    {
        var row = new TableRow();
        if (bold) row.Background = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE));
        foreach (var c in cells)
        {
            var p = new Paragraph(bold ? new Bold(new Run(c)) : new Run(c)) { Margin = new Thickness(4, 2, 4, 2) };
            row.Cells.Add(new TableCell(p) { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0.5, 0.5) });
        }
        return row;
    }
}
