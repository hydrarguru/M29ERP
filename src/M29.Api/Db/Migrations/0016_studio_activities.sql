INSERT IGNORE INTO activities (name) VALUES ('Skräddarsyning'), ('Grafisk design'), ('Webbutveckling');

DELETE FROM activities
WHERE name IN ('Målning', 'Plattsättning', 'Rivning')
  AND name NOT IN (SELECT activity FROM time_entries);
