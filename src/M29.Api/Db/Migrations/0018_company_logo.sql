CREATE TABLE company_logo (
    id TINYINT NOT NULL PRIMARY KEY,
    content_type VARCHAR(50) NOT NULL,
    content MEDIUMBLOB NOT NULL,
    CONSTRAINT ck_company_logo_single CHECK (id = 1)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_swedish_ci;
