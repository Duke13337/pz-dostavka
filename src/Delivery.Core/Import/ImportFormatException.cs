namespace Delivery.Core.Import;

/// <summary>Файл не удалось прочитать как книгу Excel нужной структуры.</summary>
public sealed class ImportFormatException : Exception
{
    public ImportFormatException(string message) : base(message)
    {
    }

    public ImportFormatException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
