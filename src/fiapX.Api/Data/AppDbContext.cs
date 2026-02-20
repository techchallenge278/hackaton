using fiapX.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace fiapX.Api.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
        {
        }

        public DbSet<VideoJob> VideoJobs => Set<VideoJob>();
    }
}
