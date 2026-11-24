CREATE TABLE users (
    id INT AUTO_INCREMENT PRIMARY KEY,
    email VARCHAR(254) NOT NULL UNIQUE,
    name VARCHAR(200) NOT NULL,
    password_hash VARCHAR(500) NOT NULL,
    role ENUM('Admin', 'Employee') NOT NULL,
    active BOOLEAN NOT NULL DEFAULT TRUE
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;

CREATE TABLE customers (
    id INT AUTO_INCREMENT PRIMARY KEY,
    number INT NOT NULL UNIQUE,
    name VARCHAR(200) NOT NULL,
    org_no VARCHAR(20) NULL,
    contact_person VARCHAR(200) NULL,
    email VARCHAR(254) NULL,
    phone VARCHAR(50) NULL,
    address VARCHAR(500) NULL
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;

CREATE TABLE categories (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(100) NOT NULL UNIQUE
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;

CREATE TABLE board_columns (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    position INT NOT NULL
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;

CREATE TABLE jobs (
    id INT AUTO_INCREMENT PRIMARY KEY,
    number VARCHAR(20) NOT NULL UNIQUE,
    customer_id INT NOT NULL,
    period CHAR(4) NOT NULL,
    seq INT NOT NULL,
    title VARCHAR(200) NOT NULL,
    description TEXT NULL,
    category_id INT NULL,
    responsible_user_id INT NULL,
    start_date DATE NULL,
    delivery_date DATE NULL,
    column_id INT NOT NULL,
    position INT NOT NULL,
    version INT NOT NULL DEFAULT 1,
    created_at DATETIME(6) NOT NULL,
    UNIQUE KEY uq_jobs_customer_period_seq (customer_id, period, seq),
    CONSTRAINT fk_jobs_customer FOREIGN KEY (customer_id) REFERENCES customers (id),
    CONSTRAINT fk_jobs_category FOREIGN KEY (category_id) REFERENCES categories (id),
    CONSTRAINT fk_jobs_user FOREIGN KEY (responsible_user_id) REFERENCES users (id),
    CONSTRAINT fk_jobs_column FOREIGN KEY (column_id) REFERENCES board_columns (id)
) DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
