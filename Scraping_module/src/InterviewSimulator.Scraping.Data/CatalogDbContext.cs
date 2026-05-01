using Microsoft.EntityFrameworkCore;

namespace InterviewSimulator.Scraping.Data;

// DbContext mínimo apuntando a UsersDB, exclusivamente para ejecutar el
// UPDATE cross-DB de reconciliación del catálogo de tecnologías
// (PARTE 4 del prompt IT Profiles). No mapea entidades — usa raw SQL.
public class CatalogDbContext : DbContext
{
    public CatalogDbContext(DbContextOptions<CatalogDbContext> options) : base(options) { }
}
