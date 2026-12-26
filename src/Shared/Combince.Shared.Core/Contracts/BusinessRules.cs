namespace Combince.Shared.Core.Contracts;

/// <summary>
/// Uygulamanın tüm iş kuralı limitleri tek yerde. Frontend'deki src/constants/rules.ts ile birebir aynı tutulmalıdır.
/// </summary>
public static class BusinessRules
{
    public static class Posts
    {
        public const int DescriptionMaxLength = 2200;
        public const int MaxTags = 10;
        public const int TagMaxLength = 30;
        public const int FeedMaxPageSize = 50;
    }

    public static class Media
    {
        public const long ImageMaxBytes = 15L * 1024 * 1024;     // 15 MB
        public const long VideoMaxBytes = 100L * 1024 * 1024;    // 100 MB
        public const int VideoMaxSeconds = 60;
        public const int VideoMinSeconds = 1;
        public const int ImageMinEdge = 320;                     // çok küçük resimler reddedilir
        public const int DisplayMaxEdge = 1440;                  // gösterim sürümü
        public const int ThumbnailMaxEdge = 480;                 // feed/grid sürümü
        public const int WebpQuality = 80;
        public const int ThumbnailWebpQuality = 70;
        public const double MinAspectRatio = 0.5;                // 1:2 (dikey)
        public const double MaxAspectRatio = 2.0;                // 2:1 (yatay)
    }

    public static class Ratings
    {
        public const double MinScore = 1.0;
        public const double MaxScore = 10.0;
        public const double Step = 0.5;
    }

    public static class Comments
    {
        public const int ContentMaxLength = 500;
        public const int MaxPageSize = 50;
    }

    public static class RateLimits
    {
        public const string Uploads = "uploads";     // 10 yükleme / 10 dk
        public const string Comments = "comments";   // 10 yorum / dk
        public const string Writes = "writes";       // 60 yazma işlemi / dk (puan, beğeni, takip, kaydet)
    }
}
