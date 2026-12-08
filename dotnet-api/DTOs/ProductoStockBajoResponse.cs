namespace Comisariato.Api.DTOs;

public sealed record ProductoStockBajoResponse(
    int ProductoID,
    string CodigoBarras,
    string Nombre,
    decimal PrecioVenta,
    int Stock,
    int StockMinimo);
