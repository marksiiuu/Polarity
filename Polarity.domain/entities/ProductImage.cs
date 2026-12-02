namespace Polarity.domain.entities
{
    /// <summary>
    /// Product picture stored separately from <see cref="Product"/> so that
    /// product listings stay lightweight. One image per product.
    /// </summary>
    public class ProductImage
    {
        public int ProductId { get; set; }

        public string ContentType { get; set; } = "image/jpeg";

        public byte[] Data { get; set; } = Array.Empty<byte>();

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}

