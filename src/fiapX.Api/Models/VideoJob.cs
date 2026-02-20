namespace fiapX.Api.Models
{
    public enum JobStatus
    {
        Queued,
        Processing,
        Done,
        Failed
    }


    public class VideoJob
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string UserId { get; set; } = "default-user";

        public string OriginalFileName { get; set; }

        public string VideoPath { get; set; }

        public string? ZipPath { get; set; }

        public JobStatus Status { get; set; } = JobStatus.Queued;

        public string? ErrorMessage { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
