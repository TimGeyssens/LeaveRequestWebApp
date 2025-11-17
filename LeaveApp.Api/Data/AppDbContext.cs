using LeaveApp.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }


    public DbSet<User> Users { get; set; }
    public DbSet<Role> Roles { get; set; }
    public DbSet<UserRole> UserRoles { get; set; }
    public DbSet<Department> Departments { get; set; }
    public DbSet<UserDepartment> UserDepartments { get; set; }
    public DbSet<Approver> Approvers { get; set; }
    public DbSet<DepartmentApprover> DepartmentApprovers { get; set; }
    public DbSet<LeaveType> LeaveTypes { get; set; }
    public DbSet<LeaveTypeApprovalLevel> LeaveTypeApprovalLevels { get; set; }
    public DbSet<LeaveRequest> LeaveRequests { get; set; }
    public DbSet<LeaveApproval> LeaveApprovals { get; set; }
    public DbSet<UserWorkPreference> UserWorkPreferences { get; set; }
    public DbSet<UserPreferenceSettings> UserPreferenceSettings { get; set; }
    public DbSet<DepartmentCapacity> DepartmentCapacities { get; set; }
    public DbSet<CalendarDayType> CalendarDayTypes { get; set; }
    public DbSet<WebhookSubscription> WebhookSubscriptions { get; set; }


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasKey(u => u.UserID);
        modelBuilder.Entity<Role>().HasKey(r => r.RoleID);
        modelBuilder.Entity<Department>().HasKey(d => d.DepartmentID);

        modelBuilder.Entity<UserDepartment>().HasKey(ud => ud.UserDepartmentID);
        modelBuilder.Entity<UserDepartment>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(ud => ud.UserID);
        modelBuilder.Entity<UserDepartment>()
            .HasOne<Department>()
            .WithMany()
            .HasForeignKey(ud => ud.DepartmentID);

        modelBuilder.Entity<Approver>().HasKey(a => a.ApproverID);
        modelBuilder.Entity<Approver>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(a => a.UserID);

        modelBuilder.Entity<DepartmentApprover>().HasKey(da => da.DepartmentApproverID);
        modelBuilder.Entity<DepartmentApprover>()
            .HasOne<Department>()
            .WithMany()
            .HasForeignKey(da => da.DepartmentID);
        modelBuilder.Entity<DepartmentApprover>()
            .HasOne<Approver>()
            .WithMany()
            .HasForeignKey(da => da.ApproverID);

        modelBuilder.Entity<LeaveType>().HasKey(lt => lt.LeaveTypeID);

        modelBuilder.Entity<LeaveRequest>().HasKey(lr => lr.RequestID);
        modelBuilder.Entity<LeaveRequest>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(lr => lr.UserID);
        modelBuilder.Entity<LeaveRequest>()
            .HasOne<LeaveType>()
            .WithMany()
            .HasForeignKey(lr => lr.LeaveTypeID);

        modelBuilder.Entity<LeaveApproval>().HasKey(la => la.ApprovalID);
        modelBuilder.Entity<LeaveApproval>()
            .HasOne<LeaveRequest>()
            .WithMany()
            .HasForeignKey(la => la.RequestID);
        modelBuilder.Entity<LeaveApproval>()
            .HasOne<LeaveRequest>()
            .WithMany()
            .HasForeignKey(la => la.RequestID)
            .OnDelete(DeleteBehavior.Restrict); // voorkomt cascade conflict



        modelBuilder.Entity<UserWorkPreference>().HasKey(p => p.PreferenceID);
        modelBuilder.Entity<UserWorkPreference>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(p => p.UserID);
        modelBuilder.Entity<UserWorkPreference>()
            .HasOne<Department>()
            .WithMany()
            .HasForeignKey(p => p.DepartmentID);

        modelBuilder.Entity<DepartmentCapacity>().HasKey(dc => dc.CapacityID);
        modelBuilder.Entity<DepartmentCapacity>()
            .HasOne<Department>()
            .WithMany()
            .HasForeignKey(dc => dc.DepartmentID);

        modelBuilder.Entity<UserPreferenceSettings>().HasKey(s => s.SettingsID);
        modelBuilder.Entity<UserPreferenceSettings>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.UserID);
        modelBuilder.Entity<UserPreferenceSettings>()
            .HasIndex(s => s.UserID)
            .IsUnique();

        modelBuilder.Entity<CalendarDayType>().HasKey(c => c.CalendarDayTypeID);
        modelBuilder.Entity<CalendarDayType>()
            .Property(c => c.Type)
            .IsRequired();


        modelBuilder.Entity<UserRole>().HasKey(ur => ur.UserRoleID);
        modelBuilder.Entity<UserRole>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(ur => ur.UserID);
        modelBuilder.Entity<UserRole>()
            .HasOne<Role>()
            .WithMany()
            .HasForeignKey(ur => ur.RoleID);


        modelBuilder.Entity<UserRole>()
            .HasOne(ur => ur.User)
            .WithMany()
            .HasForeignKey(ur => ur.UserID);

        modelBuilder.Entity<UserRole>()
            .HasOne(ur => ur.Role)
            .WithMany()
            .HasForeignKey(ur => ur.RoleID);


        modelBuilder.Entity<LeaveTypeApprovalLevel>().HasKey(l => l.LeaveTypeApprovalLevelID);
        modelBuilder.Entity<LeaveTypeApprovalLevel>()
            .HasOne<LeaveType>()
            .WithMany()
            .HasForeignKey(l => l.LeaveTypeID);

        modelBuilder.Entity<Role>().HasKey(r => r.RoleID);

        modelBuilder.Entity<WebhookSubscription>().HasKey(w => w.WebhookSubscriptionID);


    }


}


