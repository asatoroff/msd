using System.IO;
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using MoeSemeinoeDrevo.Models;
namespace MoeSemeinoeDrevo.Data;
public sealed class FamilyRepository {
 readonly string cs;
 public FamilyRepository(){var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MoeSemeinoeDrevo");Directory.CreateDirectory(dir);cs=new SqliteConnectionStringBuilder{DataSource=Path.Combine(dir,"family.db")}.ToString();using var c=new SqliteConnection(cs);c.Open();using var q=c.CreateCommand();q.CommandText="CREATE TABLE IF NOT EXISTS Trees(Id INTEGER PRIMARY KEY AUTOINCREMENT,Name TEXT NOT NULL); CREATE TABLE IF NOT EXISTS People(Id INTEGER PRIMARY KEY AUTOINCREMENT,TreeId INTEGER NOT NULL,FullName TEXT NOT NULL,BirthDate TEXT,BirthPlace TEXT,FOREIGN KEY(TreeId) REFERENCES Trees(Id));";q.ExecuteNonQuery();q.CommandText="SELECT COUNT(*) FROM Trees";if((long)q.ExecuteScalar()! == 0){q.CommandText="INSERT INTO Trees(Name) VALUES('Синюшкины'),('Поповы'),('Родичевы')";q.ExecuteNonQuery();}}
 public List<FamilyTree> GetTrees(){using var c=new SqliteConnection(cs);c.Open();using var q=c.CreateCommand();q.CommandText="SELECT Id,Name FROM Trees ORDER BY Name";using var r=q.ExecuteReader();var a=new List<FamilyTree>();while(r.Read())a.Add(new(){Id=r.GetInt64(0),Name=r.GetString(1)});return a;}
 public void AddTree(string n){using var c=new SqliteConnection(cs);c.Open();using var q=c.CreateCommand();q.CommandText="INSERT INTO Trees(Name) VALUES($n)";q.Parameters.AddWithValue("$n",n);q.ExecuteNonQuery();}
 public List<Person> GetPeople(long id){using var c=new SqliteConnection(cs);c.Open();using var q=c.CreateCommand();q.CommandText="SELECT Id,TreeId,FullName,BirthDate,BirthPlace FROM People WHERE TreeId=$id ORDER BY FullName";q.Parameters.AddWithValue("$id",id);using var r=q.ExecuteReader();var a=new List<Person>();while(r.Read())a.Add(new(){Id=r.GetInt64(0),TreeId=r.GetInt64(1),FullName=r.GetString(2),BirthDate=r.IsDBNull(3)?null:r.GetString(3),BirthPlace=r.IsDBNull(4)?null:r.GetString(4)});return a;}
 public void AddPerson(long id,string n){using var c=new SqliteConnection(cs);c.Open();using var q=c.CreateCommand();q.CommandText="INSERT INTO People(TreeId,FullName) VALUES($id,$n)";q.Parameters.AddWithValue("$id",id);q.Parameters.AddWithValue("$n",n);q.ExecuteNonQuery();}
}