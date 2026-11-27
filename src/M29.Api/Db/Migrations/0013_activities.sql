CREATE TABLE activities (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    UNIQUE KEY uq_activities_name (name)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;

INSERT IGNORE INTO activities (name)
SELECT DISTINCT activity FROM time_entries;

INSERT IGNORE INTO activities (name) VALUES
    ('Administration'), ('Målning'), ('Montering'), ('Planering'), ('Plattsättning'), ('Resa'), ('Rivning'), ('Snickeri'), ('Transport');
