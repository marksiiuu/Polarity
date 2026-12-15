using Microsoft.EntityFrameworkCore;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    /// <summary>
    /// Generates sequential, concurrency-safe entity codes (CUS-0001, PRD-0001, SUP-0001, EMP-0001)
    /// inside a database transaction so codes are never reused or duplicated.
    /// </summary>
    public static class CodeGeneratorService
    {
        public static async Task<string> NextCodeAsync(TenantErpDbContext db, string sequenceName, string prefix)
        {
            // Ensure we are inside a transaction or start a Serializable one for atomic increment
            bool ownsTx = db.Database.CurrentTransaction == null;
            var tx = ownsTx
                ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable)
                : null;

            try
            {
                var seq = await db.CodeSequences.FirstOrDefaultAsync(s => s.SequenceName == sequenceName);
                if (seq == null)
                {
                    int seedMax = await GetExistingMaxAsync(db, sequenceName, prefix);
                    seq = new CodeSequence { SequenceName = sequenceName, LastValue = seedMax };
                    db.CodeSequences.Add(seq);
                    await db.SaveChangesAsync();
                }

                // Loop until we find a code not already taken (protects against manual codes)
                string candidate;
                do
                {
                    seq.LastValue += 1;
                    candidate = $"{prefix}-{seq.LastValue:D4}";
                }
                while (await CodeExistsAsync(db, sequenceName, candidate));

                await db.SaveChangesAsync();
                if (tx != null) await tx.CommitAsync();
                return candidate;
            }
            catch
            {
                if (tx != null) await tx.RollbackAsync();
                throw;
            }
            finally
            {
                if (tx != null) await tx.DisposeAsync();
            }
        }

        private static async Task<int> GetExistingMaxAsync(TenantErpDbContext db, string sequenceName, string prefix)
        {
            List<string> codes = sequenceName switch
            {
                "Customer" => await db.Customers.Select(c => c.CustomerCode).ToListAsync(),
                "Product" => await db.Products.Select(p => p.ProductCode).ToListAsync(),
                "Supplier" => await db.Suppliers.Select(s => s.SupplierCode).ToListAsync(),
                "Employee" => await db.Employees.Select(e => e.EmployeeCode).ToListAsync(),
                "Branch" => await db.Branches.Select(b => b.BranchCode).ToListAsync(),
                "Department" => await db.Departments.Select(d => d.DepartmentCode).ToListAsync(),
                _ => new List<string>()
            };

            int max = 0;
            string pfx = prefix + "-";
            foreach (var c in codes)
            {
                if (c.StartsWith(pfx, StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(c[pfx.Length..], out int num) && num > max)
                {
                    max = num;
                }
            }
            return max;
        }

        private static Task<bool> CodeExistsAsync(TenantErpDbContext db, string sequenceName, string code) =>
            sequenceName switch
            {
                "Customer" => db.Customers.AnyAsync(c => c.CustomerCode == code),
                "Product" => db.Products.AnyAsync(p => p.ProductCode == code),
                "Supplier" => db.Suppliers.AnyAsync(s => s.SupplierCode == code),
                "Employee" => db.Employees.AnyAsync(e => e.EmployeeCode == code),
                "Branch" => db.Branches.AnyAsync(b => b.BranchCode == code),
                "Department" => db.Departments.AnyAsync(d => d.DepartmentCode == code),
                _ => Task.FromResult(false)
            };
    }
}

