# Notes
- Please note that I did this project all by myself, I tried to get into contact with my group and none responded except one, five days before the assignment was due
- Running the "Client" program runs an SSH server that you can connect to, by default you can access the application by running ``ssh 127.0.0.1 -p 4342``. If you have already connected to an ssh server on the host 127.0.0.1, you will need to clear out the existing identity in the known_hosts (under ~/.ssh/ on Linux systems) file to be able to connect.
- Running the client or server from outside their respective folders will break the lookup process for the configuration file

# Prerequisites
- .net 10/11 SDK installed on your machine
- Postgresql Server

# Configuration
By default, the SSH server runs on port 4342 and looks for the backend on the loopback (127.0.0.1) address. The backend runs on port 4343. If you want to change this, go to the corresponding Program.cs file and edit the constants there.

# Running
- Run the following on the postgresql server to create the required table
```
  create table users
  (
  username      varchar(32) not null
  primary key,
  password_hash bytea,
  salt          bytea,
  wins          integer
  );
```
- Clone the repository
```
git clone https://github.com/TypicalNameTag23/TuiTacToe.git
```
- Run the setup script to generate SSH keys and config file templates
```
cd Scripts
dotnet run

# run initial setup scripts
```
- Edit config.txt in Server project; add the connection string in format ``Host=...;Port=...;Database=...;Username=...;Password=...`` to new line under ``CONNECTION_STRING``
- Run the server
```
cd Path/To/TuiTacToe/Server
dotnet run
```
- Run the SSH server
```
cd Path/To/TuiTacToe/SshClient
dotnet run
```
- Connect over SSH

# AI Disclosure
No AI was used in the making of this project.
