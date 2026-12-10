using System;
using System.Data.SqlClient;
using System.IO;
using System.Text.RegularExpressions;

namespace SyntunChangeGuard {
    internal static class DatabaseSetup {
        internal static void Prepare(StorageProfile profile,string root,string member){
            PrepareDatabase(new SqlConnectionStringBuilder(profile.ConnectionString()),root,member);
        }
        internal static void PrepareDatabase(SqlConnectionStringBuilder options,string root,string member){
            string name=options.InitialCatalog;
            if(name.Length>128 || Array.Exists(new[]{"master","tempdb","model","msdb"},n=>String.Equals(n,name,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("یک بانک اختصاصی برای سینتون انتخاب کنید.");
            string script=File.ReadAllText(Path.Combine(root,"network","CreateSharedCatalog.sql"));
            int start=script.IndexOf("IF OBJECT_ID",StringComparison.Ordinal);
            if(start<0) throw new InvalidDataException("اسکریپت راه‌اندازی معتبر نیست.");
            options.InitialCatalog="master";
            using(var db=new SqlConnection(options.ConnectionString)){
                db.Open();
                using(var create=new SqlCommand("IF DB_ID(@db) IS NULL BEGIN DECLARE @sql nvarchar(300)=N'CREATE DATABASE '+QUOTENAME(@db); EXEC(@sql); END",db)){
                    create.Parameters.Add("@db",System.Data.SqlDbType.NVarChar,128).Value=name;create.ExecuteNonQuery();
                }
                db.ChangeDatabase(name);
                using(var tx=db.BeginTransaction()){
                    foreach(string batch in Regex.Split(script.Substring(start),@"(?im)^\s*GO\s*$")){
                        if(batch.Trim().Length>0)using(var cmd=new SqlCommand(batch,db,tx))cmd.ExecuteNonQuery();
                    }
                    if(member.Length>0)using(var grant=new SqlCommand(
                        "IF SUSER_SID(@n) IS NULL THROW 51003, 'Login does not exist.',1; "+
                        "DECLARE @q nvarchar(258)=QUOTENAME(@n); IF DATABASE_PRINCIPAL_ID(@n) IS NULL EXEC(N'CREATE USER '+@q+N' FOR LOGIN '+@q); "+
                        "IF NOT EXISTS(SELECT 1 FROM sys.database_principals WHERE name=@n AND sid=SUSER_SID(@n)) THROW 51004,'Database user does not match login.',1; "+
                        "IF IS_ROLEMEMBER('ChangeGuardEditors',@n)=0 EXEC(N'ALTER ROLE ChangeGuardEditors ADD MEMBER '+@q);",db,tx)){
                        grant.Parameters.Add("@n",System.Data.SqlDbType.NVarChar,128).Value=member;grant.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
            }
        }
    }
}
