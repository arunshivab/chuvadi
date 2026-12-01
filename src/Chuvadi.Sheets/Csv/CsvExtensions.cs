using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Chuvadi.Sheets.Internal;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Csv;

/// <summary>One-line CSV exports (since 2.3.0), mirroring <c>ToXlsx</c>. Each returns the <see cref="CsvWriteReport"/>:
/// check <see cref="CsvWriteReport.FormulaLikeCount"/> before handing a file to a spreadsheet app.</summary>
public static class CsvExtensions
{
    /// <summary>Writes the sequence to a CSV file: a header row of column names (unless
    /// <see cref="CsvWriterOptions.WriteHeaderRow"/> is false), then one record per item, from T's public properties
    /// (the same columns, order and <c>[Column]</c> headers as <c>ToXlsx</c>).</summary>
    public static CsvWriteReport ToCsv<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        this IEnumerable<T> source, string path, CsvWriterOptions? options = null)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        using var w = CsvWriter.Create(path, options);
        WriteItems(w, source, options ?? new CsvWriterOptions());
        return w.Save();
    }

    /// <summary>As <see cref="ToCsv{T}(IEnumerable{T}, string, CsvWriterOptions?)"/>, to a stream (left open).</summary>
    public static CsvWriteReport ToCsv<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        this IEnumerable<T> source, Stream output, CsvWriterOptions? options = null)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        using var w = CsvWriter.Create(output, options);
        WriteItems(w, source, options ?? new CsvWriterOptions());
        return w.Save();
    }

    /// <summary>Writes a DataTable: a header row of column names (unless <see cref="CsvWriterOptions.WriteHeaderRow"/>
    /// is false), then its rows. DBNull writes an empty field.</summary>
    public static CsvWriteReport ToCsv(this DataTable table, string path, CsvWriterOptions? options = null)
    {
        if (table is null) throw new ArgumentNullException(nameof(table));
        using var w = CsvWriter.Create(path, options);
        WriteTable(w, table, options ?? new CsvWriterOptions());
        return w.Save();
    }

    /// <summary>As <see cref="ToCsv(DataTable, string, CsvWriterOptions?)"/>, to a stream (left open).</summary>
    public static CsvWriteReport ToCsv(this DataTable table, Stream output, CsvWriterOptions? options = null)
    {
        if (table is null) throw new ArgumentNullException(nameof(table));
        using var w = CsvWriter.Create(output, options);
        WriteTable(w, table, options ?? new CsvWriterOptions());
        return w.Save();
    }

    /// <summary>Writes one sheet (see <see cref="CsvWriter.WriteSheet"/>): values, never formulas.</summary>
    public static CsvWriteReport ToCsv(this Sheet sheet, string path, CsvWriterOptions? options = null)
    {
        if (sheet is null) throw new ArgumentNullException(nameof(sheet));
        using var w = CsvWriter.Create(path, options);
        w.WriteSheet(sheet);
        return w.Save();
    }

    /// <summary>As <see cref="ToCsv(Sheet, string, CsvWriterOptions?)"/>, to a stream (left open).</summary>
    public static CsvWriteReport ToCsv(this Sheet sheet, Stream output, CsvWriterOptions? options = null)
    {
        if (sheet is null) throw new ArgumentNullException(nameof(sheet));
        using var w = CsvWriter.Create(output, options);
        w.WriteSheet(sheet);
        return w.Save();
    }

    private static void WriteItems<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        CsvWriter w, IEnumerable<T> source, CsvWriterOptions o)
    {
        var cols = TypeAccessor<T>.Columns;
        if (o.WriteHeaderRow)
        {
            var header = new object?[cols.Count];
            for (int i = 0; i < cols.Count; i++) header[i] = cols[i].Header;
            w.WriteRow(header);
        }
        var buffer = new object?[cols.Count];
        foreach (var item in source)
        {
            if (item is null) { Array.Clear(buffer); w.WriteRow(buffer); continue; }
            TypeAccessor<T>.Extract(item, buffer);
            w.WriteRow(buffer);
        }
    }

    private static void WriteTable(CsvWriter w, DataTable table, CsvWriterOptions o)
    {
        if (o.WriteHeaderRow)
        {
            var header = new object?[table.Columns.Count];
            for (int i = 0; i < header.Length; i++) header[i] = table.Columns[i].ColumnName;
            w.WriteRow(header);
        }
        foreach (DataRow row in table.Rows)
        {
            if (row.RowState == DataRowState.Deleted) continue;
            w.WriteRow(row.ItemArray);
        }
    }
}
