using System;
using Microsoft.EntityFrameworkCore;
using Interview_Base.Models;
using Interview_Base.Models.Profiles;

namespace Interview_Base.Data;

/// <summary>
/// DbContext generado por scaffold — configurado para Database First
/// </summary>
public partial class UsersDbContext : DbContext
{
    public UsersDbContext() { }

    public UsersDbContext(DbContextOptions<UsersDbContext> options)
        : base(options) { }

    public virtual DbSet<Rol> Roles { get; set; }
    public virtual DbSet<Usuario> Usuarios { get; set; }
    public virtual DbSet<RefreshToken> RefreshTokens { get; set; }
    public virtual DbSet<AuditLog> AuditLogs { get; set; }
    public virtual DbSet<LoginAttempt> LoginAttempts { get; set; }
    public virtual DbSet<VwUsuariosActivo> VwUsuariosActivos { get; set; }
    public virtual DbSet<InterviewSession> InterviewSessions { get; set; }
    public virtual DbSet<InterviewMessage> InterviewMessages { get; set; }

    // Perfiles de TI (Fase 1 del sistema de perfiles)
    public virtual DbSet<ITArea> ITAreas { get; set; }
    public virtual DbSet<ITProfile> ITProfiles { get; set; }
    public virtual DbSet<Technology> Technologies { get; set; }
    public virtual DbSet<ProfileTechnology> ProfileTechnologies { get; set; }
    public virtual DbSet<ProfileLevel> ProfileLevels { get; set; }
    public virtual DbSet<ProfileCertification> ProfileCertifications { get; set; }

    // Junction N:M entre sesiones y tecnologías (Fase 2)
    public virtual DbSet<InterviewSessionTechnology> InterviewSessionTechnologies { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Rol 
        modelBuilder.Entity<Rol>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("Roles");

            entity.Property(e => e.Nombre).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Descripcion).HasMaxLength(200);

            entity.HasIndex(e => e.Nombre).IsUnique();
        });

        // Usuario 
        modelBuilder.Entity<Usuario>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("Usuarios");

            entity.Property(e => e.Id).HasDefaultValueSql("(newid())");
            entity.Property(e => e.Nombre).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Email).HasMaxLength(255).IsRequired();
            entity.Property(e => e.PasswordHash).HasMaxLength(500).IsRequired();
            entity.Property(e => e.Activo).HasDefaultValue(true);
            entity.Property(e => e.Bloqueado).HasDefaultValue(false);
            entity.Property(e => e.IntentosLogin).HasDefaultValue(0);
            entity.Property(e => e.FechaCreacion).HasDefaultValueSql("(getdate())");

            entity.HasIndex(e => e.Email).IsUnique();

            entity.HasOne(d => d.Rol)
                  .WithMany(p => p.Usuarios)
                  .HasForeignKey(d => d.RolId)
                  .OnDelete(DeleteBehavior.ClientSetNull);
        });

        // RefreshToken 
        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("RefreshTokens");

            entity.Property(e => e.Token).HasMaxLength(500).IsRequired();
            entity.Property(e => e.FechaCreacion).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.Revocado).HasDefaultValue(false);
            entity.Property(e => e.ReemplazadoPor).HasMaxLength(500);
            entity.Property(e => e.DireccionIp).HasColumnName("DireccionIP").HasMaxLength(50);
            entity.Property(e => e.UserAgent).HasMaxLength(500);

            entity.HasOne(d => d.Usuario)
                  .WithMany(p => p.RefreshTokens)
                  .HasForeignKey(d => d.UsuarioId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        //  AuditLog 
        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("AuditLogs");

            entity.Property(e => e.Accion).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Entidad).HasMaxLength(100);
            entity.Property(e => e.EntidadId).HasMaxLength(100);
            entity.Property(e => e.DireccionIp).HasColumnName("DireccionIP").HasMaxLength(50);
            entity.Property(e => e.UserAgent).HasMaxLength(500);
            entity.Property(e => e.Fecha).HasDefaultValueSql("(getdate())");

            entity.HasOne(d => d.Usuario)
                  .WithMany(p => p.AuditLogs)
                  .HasForeignKey(d => d.UsuarioId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // LoginAttempt 
        modelBuilder.Entity<LoginAttempt>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("LoginAttempts");

            entity.Property(e => e.Email).HasMaxLength(255).IsRequired();
            entity.Property(e => e.DireccionIp).HasColumnName("DireccionIP").HasMaxLength(50);
            entity.Property(e => e.UserAgent).HasMaxLength(500);
            entity.Property(e => e.MensajeError).HasMaxLength(500);
            entity.Property(e => e.Fecha).HasDefaultValueSql("(getdate())");
        });

        // InterviewSession
        modelBuilder.Entity<InterviewSession>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("InterviewSessions");

            entity.Property(e => e.Id).HasDefaultValueSql("(newid())");
            entity.Property(e => e.TipoEntrevista).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Tecnologia).HasMaxLength(50);
            entity.Property(e => e.Nivel).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Estado).HasMaxLength(20).IsRequired().HasDefaultValue("EnCurso");
            entity.Property(e => e.SystemPrompt).IsRequired();
            entity.Property(e => e.FechaInicio).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.DuracionMinutos).HasDefaultValue(30);

            // Persona del entrevistador (módulo de voz).
            entity.Property(e => e.EntrevistadorNombre).HasMaxLength(50);
            entity.Property(e => e.EntrevistadorGenero).HasMaxLength(10);

            entity.HasOne(d => d.Usuario)
                  .WithMany(p => p.InterviewSessions)
                  .HasForeignKey(d => d.UsuarioId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(d => d.Profile)
                  .WithMany()
                  .HasForeignKey(d => d.ITProfileId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // InterviewMessage
        modelBuilder.Entity<InterviewMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("InterviewMessages");

            entity.Property(e => e.Rol).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Contenido).IsRequired();
            entity.Property(e => e.FechaCreacion).HasDefaultValueSql("(getdate())");

            entity.HasOne(d => d.Session)
                  .WithMany(p => p.Mensajes)
                  .HasForeignKey(d => d.SessionId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.SessionId, e.Orden });
        });

        // Vista: vw_UsuariosActivos
        modelBuilder.Entity<VwUsuariosActivo>(entity =>
        {
            entity.HasNoKey();
            entity.ToView("vw_UsuariosActivos");

            entity.Property(e => e.Nombre).HasMaxLength(100);
            entity.Property(e => e.Email).HasMaxLength(255);
            entity.Property(e => e.Rol).HasMaxLength(50);
        });

        // ── Sistema de Perfiles de TI ──────────────────────

        modelBuilder.Entity<ITArea>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("ITAreas");
            entity.Property(e => e.Name).HasMaxLength(100).IsRequired();
            entity.Property(e => e.ColorHex).HasMaxLength(7).IsRequired();
            entity.HasIndex(e => e.Name).IsUnique();
        });

        modelBuilder.Entity<ITProfile>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("ITProfiles");
            entity.Property(e => e.Name).HasMaxLength(150).IsRequired();
            entity.Property(e => e.Icon).HasMaxLength(10).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(1000).IsRequired();

            entity.HasOne(p => p.Area)
                  .WithMany(a => a.Profiles)
                  .HasForeignKey(p => p.ITAreaId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(e => new { e.ITAreaId, e.Name }).IsUnique();
        });

        modelBuilder.Entity<Technology>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("Technologies");
            entity.Property(e => e.Name).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Category).HasMaxLength(50).IsRequired();
            entity.Property(e => e.ScrapingKeywords).HasMaxLength(1000);
            entity.Property(e => e.IsScraped).HasDefaultValue(false);

            entity.HasIndex(e => e.Name).IsUnique();
        });

        modelBuilder.Entity<ProfileTechnology>(entity =>
        {
            entity.HasKey(pt => new { pt.ITProfileId, pt.TechnologyId });
            entity.ToTable("ProfileTechnologies");

            entity.HasOne(pt => pt.Profile)
                  .WithMany(p => p.ProfileTechnologies)
                  .HasForeignKey(pt => pt.ITProfileId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(pt => pt.Technology)
                  .WithMany(t => t.ProfileTechnologies)
                  .HasForeignKey(pt => pt.TechnologyId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProfileLevel>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("ProfileLevels");
            entity.Property(e => e.Level).HasConversion<int>();

            entity.HasOne(pl => pl.Profile)
                  .WithMany(p => p.AvailableLevels)
                  .HasForeignKey(pl => pl.ITProfileId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.ITProfileId, e.Level }).IsUnique();
        });

        modelBuilder.Entity<ProfileCertification>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.ToTable("ProfileCertifications");
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();

            entity.HasOne(c => c.Profile)
                  .WithMany(p => p.Certifications)
                  .HasForeignKey(c => c.ITProfileId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Junction InterviewSession ↔ Technology (Fase 2)
        modelBuilder.Entity<InterviewSessionTechnology>(entity =>
        {
            entity.HasKey(ist => new { ist.InterviewSessionId, ist.TechnologyId });
            entity.ToTable("InterviewSessionTechnologies");

            entity.HasOne(ist => ist.Session)
                  .WithMany(s => s.SelectedTechnologies)
                  .HasForeignKey(ist => ist.InterviewSessionId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(ist => ist.Technology)
                  .WithMany()
                  .HasForeignKey(ist => ist.TechnologyId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
