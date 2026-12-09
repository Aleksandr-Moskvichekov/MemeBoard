using Microsoft.EntityFrameworkCore;
using MemeBoard.Models;

namespace MemeBoard.Data;

public sealed class MemeBoardDbContext(DbContextOptions<MemeBoardDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Meme> Memes => Set<Meme>();
    public DbSet<Like> Likes => Set<Like>();
    public DbSet<Comment> Comments => Set<Comment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var users = modelBuilder.Entity<User>();
        users.ToTable("users");
        users.HasKey(user => user.Id);
        users.Property(user => user.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .HasDefaultValueSql("gen_random_uuid()");
        users.Property(user => user.KeycloakId)
            .HasColumnName("keycloak_id")
            .HasMaxLength(64)
            .IsRequired();
        users.Property(user => user.Username)
            .HasColumnName("username")
            .HasMaxLength(64)
            .IsRequired();
        users.Property(user => user.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        users.HasIndex(user => user.KeycloakId)
            .IsUnique()
            .HasDatabaseName("ux_users_keycloak_id");

        var memes = modelBuilder.Entity<Meme>();
        memes.ToTable("memes");
        memes.HasKey(meme => meme.Id);
        memes.Property(meme => meme.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .HasDefaultValueSql("gen_random_uuid()");
        memes.Property(meme => meme.AuthorId)
            .HasColumnName("author_id")
            .HasColumnType("uuid")
            .IsRequired();
        memes.Property(meme => meme.Title)
            .HasColumnName("title")
            .HasMaxLength(120)
            .IsRequired();
        memes.Property(meme => meme.ObjectKey)
            .HasColumnName("object_key")
            .HasMaxLength(512)
            .IsRequired();
        memes.Property(meme => meme.OriginalFileName)
            .HasColumnName("original_file_name")
            .HasMaxLength(255)
            .IsRequired();
        memes.Property(meme => meme.ContentType)
            .HasColumnName("content_type")
            .HasMaxLength(100)
            .IsRequired();
        memes.Property(meme => meme.FileSize)
            .HasColumnName("file_size")
            .HasColumnType("bigint")
            .IsRequired();
        memes.Property(meme => meme.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        memes.HasIndex(meme => meme.ObjectKey)
            .IsUnique()
            .HasDatabaseName("ux_memes_object_key");
        memes.HasOne(meme => meme.Author)
            .WithMany(user => user.Memes)
            .HasForeignKey(meme => meme.AuthorId)
            .OnDelete(DeleteBehavior.NoAction);

        var likes = modelBuilder.Entity<Like>();
        likes.ToTable("likes");
        likes.HasKey(like => like.Id);
        likes.Property(like => like.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .HasDefaultValueSql("gen_random_uuid()");
        likes.Property(like => like.UserId)
            .HasColumnName("user_id")
            .HasColumnType("uuid")
            .IsRequired();
        likes.Property(like => like.MemeId)
            .HasColumnName("meme_id")
            .HasColumnType("uuid")
            .IsRequired();
        likes.Property(like => like.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        likes.HasIndex(like => new { like.UserId, like.MemeId })
            .IsUnique()
            .HasDatabaseName("ux_likes_user_id_meme_id");
        likes.HasOne(like => like.User)
            .WithMany(user => user.Likes)
            .HasForeignKey(like => like.UserId)
            .OnDelete(DeleteBehavior.NoAction);
        likes.HasOne(like => like.Meme)
            .WithMany(meme => meme.Likes)
            .HasForeignKey(like => like.MemeId)
            .OnDelete(DeleteBehavior.Cascade);

        var comments = modelBuilder.Entity<Comment>();
        comments.ToTable("comments");
        comments.HasKey(comment => comment.Id);
        comments.Property(comment => comment.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .HasDefaultValueSql("gen_random_uuid()");
        comments.Property(comment => comment.UserId)
            .HasColumnName("user_id")
            .HasColumnType("uuid")
            .IsRequired();
        comments.Property(comment => comment.MemeId)
            .HasColumnName("meme_id")
            .HasColumnType("uuid")
            .IsRequired();
        comments.Property(comment => comment.ParentId)
            .HasColumnName("parent_id")
            .HasColumnType("uuid");
        comments.Property(comment => comment.Content)
            .HasColumnName("content")
            .HasMaxLength(2000)
            .IsRequired();
        comments.Property(comment => comment.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        comments.Property(comment => comment.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamp with time zone");
        comments.HasIndex(comment => comment.MemeId)
            .HasDatabaseName("ix_comments_meme_id");
        comments.HasIndex(comment => comment.ParentId)
            .HasDatabaseName("ix_comments_parent_id");
        comments.HasIndex(comment => comment.CreatedAt)
            .HasDatabaseName("ix_comments_created_at");
        comments.HasOne(comment => comment.User)
            .WithMany(user => user.Comments)
            .HasForeignKey(comment => comment.UserId)
            .OnDelete(DeleteBehavior.NoAction);
        comments.HasOne(comment => comment.Meme)
            .WithMany(meme => meme.Comments)
            .HasForeignKey(comment => comment.MemeId)
            .OnDelete(DeleteBehavior.Cascade);
        comments.HasOne(comment => comment.Parent)
            .WithMany(comment => comment.Replies)
            .HasForeignKey(comment => new { comment.ParentId, comment.MemeId })
            .HasPrincipalKey(comment => new { comment.Id, comment.MemeId })
            .OnDelete(DeleteBehavior.NoAction);

        base.OnModelCreating(modelBuilder);
    }
}
