namespace StockMind.Models;

public sealed record BundlePhotoItem(string Name, string? Url);
public sealed record BundlePhotoViewModel(IReadOnlyList<BundlePhotoItem> Items, bool Eager);
