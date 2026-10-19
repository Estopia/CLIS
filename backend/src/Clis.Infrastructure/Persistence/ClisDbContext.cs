using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence;

public sealed class ClisDbContext(DbContextOptions<ClisDbContext> options) : DbContext(options);
