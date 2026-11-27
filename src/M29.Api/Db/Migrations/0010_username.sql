-- IF [NOT] EXISTS lets the script be rerun after a failed unique index (two emails with the same part before @) has been fixed by hand.
ALTER TABLE users ADD COLUMN IF NOT EXISTS username VARCHAR(50) NULL AFTER id;
UPDATE users SET username = SUBSTRING_INDEX(email, '@', 1) WHERE username IS NULL;
ALTER TABLE users MODIFY username VARCHAR(50) NOT NULL, ADD UNIQUE INDEX IF NOT EXISTS ux_users_username (username);
ALTER TABLE users DROP COLUMN IF EXISTS email;
