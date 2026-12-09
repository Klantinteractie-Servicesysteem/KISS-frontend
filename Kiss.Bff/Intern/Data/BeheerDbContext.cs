using Kiss.Bff.Beheer.Gespreksresultaten.Data.Entities;
using Kiss.Bff.Beheer.Links.Data.Entities;
using Kiss.Bff.Beheer.Verwerking;
using Kiss.Bff.Intern.ContactmomentDetails.Data.Entities;
using Kiss.Bff.Intern.ContactverzoekenVragensets;
using Kiss.Bff.Intern.Kanalen.Data.Entities;
using Kiss.Bff.Intern.Zoeken;
using Kiss.Bff.NieuwsEnWerkinstructies.Data.Entities;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;


namespace Kiss.Bff.Beheer.Data
{
    public class BeheerDbContext : DbContext, IDataProtectionKeyContext
    {

        public BeheerDbContext(DbContextOptions<BeheerDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Bericht>(b =>
            {
                b.Property(x => x.Type).HasMaxLength(200).IsRequired();
                b.HasIndex(x => x.Type);

                b.Property(x => x.Inhoud).IsRequired();
                b.Property(x => x.Titel).IsRequired();
            });

            modelBuilder.Entity<BerichtGelezen>(g =>
            {
                g.HasKey(x => new { x.UserId, x.BerichtId });
            });

            modelBuilder.Entity<Gespreksresultaat>(r =>
            {
                r.HasIndex(x => x.Definitie).IsUnique();
            });

            modelBuilder.Entity<VerwerkingsLog>(r => r.Property(l => l.InsertedAt).HasDefaultValueSql("NOW()").ValueGeneratedOnAdd());

            modelBuilder.Entity<ContactmomentDetails>(l =>
            {
                l.HasIndex(x => x.Vraag);
                l.HasIndex(x => x.VerantwoordelijkeAfdeling);

                l.HasMany(c => c.Bronnen)
                    .WithOne(b => b.ContactmomentDetails)
                    .HasForeignKey(b => b.ContactmomentDetailsId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ContactVerzoekVragenSet>()
                .Property(p => p.JsonVragen)
                .HasColumnType("json");

            modelBuilder.Entity<Kanaal>(k => {
                k.HasIndex(p => p.Naam).IsUnique();
                k.Property(p => p.Naam).IsRequired();

            });

            modelBuilder.Entity<ZoekInstelling>(z =>
            {
                z.HasKey(p => p.Id);
                z.Property(p => p.Id).ValueGeneratedNever();
                z.ToTable(t => t.HasCheckConstraint("CK_ZoekInstellingen_Singleton", "\"Id\" = 1"));
            });

            modelBuilder.Entity<ZoekBronInstelling>(z =>
            {
                z.HasKey(p => p.Index);
                z.Property(p => p.Index).HasMaxLength(255);
            });
        }

        public DbSet<ZoekBronInstelling> ZoekBronInstellingen { get; set; } = null!;
        public DbSet<ZoekInstelling> ZoekInstellingen { get; set; } = null!;
        public DbSet<Bericht> Berichten { get; set; } = null!;
        public DbSet<Skill> Skills { get; set; } = null!;
        public DbSet<BerichtGelezen> Gelezen { get; set; } = null!;
        public DbSet<Link> Links { get; set; } = null!;
        public DbSet<Gespreksresultaat> Gespreksresultaten { get; set; } = null!;
        public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;
        public DbSet<VerwerkingsLog> VerwerkingsLogs { get; set; } = null!;
        public DbSet<ContactmomentDetails> ContactMomentDetails { get; set; } = null!;
        public DbSet<ContactmomentDetailsBron> ContactMomentDetailsBronnen { get; set; } = null!;
        public DbSet<ContactVerzoekVragenSet> ContactVerzoekVragenSets { get; set; } = null!;
        public DbSet<Kanaal> Kanalen { get; set; } = null!;
    }
}
