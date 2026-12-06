using Microsoft.Extensions.Configuration;
using Npgsql;

namespace CEMIS.Common;

/// <summary>
/// Chuẩn hóa chuỗi kết nối PostgreSQL từ ConnectionStrings:DefaultConnection hoặc DATABASE_URL.
/// Hỗ trợ cả định dạng key-value của Npgsql lẫn URI postgres:// / postgresql:// (Neon, Render).
/// Không ghi mật khẩu vào log hoặc ngoại lệ.
/// </summary>
public static class DatabaseConnectionHelper
{
    public static string ResolveConnectionString(IConfiguration configuration)
    {
        var raw = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(raw))
        {
            raw = configuration["DATABASE_URL"];
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new InvalidOperationException(
                "Thiếu chuỗi kết nối PostgreSQL. Vui lòng cấu hình biến môi trường ConnectionStrings__DefaultConnection hoặc DATABASE_URL.");
        }

        raw = raw.Trim();
        if (raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return ConvertPostgresUriToNpgsql(raw);
        }

        return raw;
    }

    private static string ConvertPostgresUriToNpgsql(string uriString)
    {
        if (!Uri.TryCreate(uriString, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("Định dạng DATABASE_URL / DefaultConnection không hợp lệ.");
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
            Database = uri.AbsolutePath.TrimStart('/'),
            SslMode = SslMode.Require
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var parts = uri.UserInfo.Split(':', 2);
            builder.Username = Uri.UnescapeDataString(parts[0]);
            if (parts.Length > 1)
            {
                builder.Password = Uri.UnescapeDataString(parts[1]);
            }
        }

        // Xử lý các tham số truy vấn phổ biến từ Neon/Render (sslmode, channel_binding, pooling...)
        var query = uri.Query.TrimStart('?');
        if (!string.IsNullOrEmpty(query))
        {
            foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = pair.Split('=', 2);
                var key = Uri.UnescapeDataString(kv[0]).Trim().ToLowerInvariant();
                var val = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]).Trim() : string.Empty;

                switch (key)
                {
                    case "sslmode":
                        if (Enum.TryParse<SslMode>(val.Replace("-", ""), true, out var sslMode))
                            builder.SslMode = sslMode;
                        break;
                    case "channel_binding":
                        if (Enum.TryParse<ChannelBinding>(val, true, out var cb))
                            builder.ChannelBinding = cb;
                        break;
                    case "pooling":
                        if (bool.TryParse(val, out var pooling))
                            builder.Pooling = pooling;
                        break;
                }
            }
        }

        return builder.ConnectionString;
    }
}
