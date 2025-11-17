Write-Host "Dropping database..."
dotnet ef database drop --force --verbose

Write-Host "Removing existing migrations..."
Remove-Item -Recurse -Force .\\Migrations

Write-Host "Creating new migration..."
dotnet ef migrations add InitialCreate

Write-Host "Updating database..."
dotnet ef database update

Write-Host "✅ Database reset and migrated successfully."