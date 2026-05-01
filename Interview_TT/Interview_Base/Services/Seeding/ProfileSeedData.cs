using Interview_Base.Models.Profiles;

namespace Interview_Base.Services.Seeding;

internal static class ProfileSeedData
{
    public record AreaInfo(string Name, string ColorHex);

    public record ProfileInfo(
        string AreaName,
        string Name,
        string Icon,
        string Description,
        SeniorityLevel[] Levels,
        string[] CoreTechs,
        string[] ComplementaryTechs,
        string[] Certifications);

    // ── Áreas ──────────────────────────────────────────
    public static readonly AreaInfo[] Areas =
    {
        new("Desarrollo de Software",     "#e94560"),
        new("Datos e IA",                 "#0f3460"),
        new("DevOps / Cloud / SRE",       "#16c79a"),
        new("Ciberseguridad",             "#ff6b35"),
        new("Redes e Infraestructura",    "#7b68ee"),
        new("QA / Testing",               "#ffd93d"),
        new("ERP / Consultoría",          "#6bcb77"),
        new("Gestión y Producto",         "#4d96ff"),
        new("UX / UI Design",             "#ff78ae"),
    };

    // ── Catálogo de categorías por tecnología ──────────
    // Cualquier tech no listada aquí se categoriza por defecto como "Tool".
    public static readonly Dictionary<string, string> TechCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        // Languages
        ["C#"] = "Language", ["Java"] = "Language", ["Python"] = "Language",
        ["JavaScript"] = "Language", ["TypeScript"] = "Language", ["Swift"] = "Language",
        ["Kotlin"] = "Language", ["Dart"] = "Language", ["Go"] = "Language",
        ["Rust"] = "Language", ["PHP"] = "Language", ["Scala"] = "Language",
        ["R"] = "Language", ["C++"] = "Language", ["Apex"] = "Language",
        ["ABAP"] = "Language", ["HTML5"] = "Language", ["CSS3"] = "Language",
        ["Bash"] = "Language", ["PowerShell"] = "Language", ["T-SQL"] = "Language",
        ["PL/SQL"] = "Language", ["PL/pgSQL"] = "Language", ["SQL"] = "Language",
        ["SOQL"] = "Language", ["SOSL"] = "Language", ["DAX"] = "Language",

        // Frameworks
        [".NET / ASP.NET Core"] = "Framework", [".NET Core"] = "Framework",
        [".NET MAUI"] = "Framework", ["Spring Boot"] = "Framework",
        ["Django"] = "Framework", ["FastAPI"] = "Framework", ["Flask"] = "Framework",
        ["Express.js"] = "Framework", ["NestJS"] = "Framework", ["Laravel"] = "Framework",
        ["Angular"] = "Framework", ["Vue.js"] = "Framework", ["React"] = "Framework",
        ["Next.js"] = "Framework", ["Nuxt.js"] = "Framework", ["React Native"] = "Framework",
        ["Flutter"] = "Framework", ["SwiftUI"] = "Framework", ["UIKit"] = "Framework",
        ["Jetpack Compose"] = "Framework", ["Xamarin"] = "Framework",
        ["Entity Framework"] = "Framework", ["Hibernate"] = "Framework",
        ["Sequelize"] = "Framework", ["Node.js"] = "Framework",
        ["Apache Spark"] = "Framework", ["Apache Airflow"] = "Framework",
        ["Pandas"] = "Framework", ["NumPy"] = "Framework", ["SciPy"] = "Framework",
        ["Scikit-learn"] = "Framework", ["TensorFlow"] = "Framework",
        ["PyTorch"] = "Framework", ["Keras"] = "Framework",
        ["Hugging Face Transformers"] = "Framework", ["LangChain"] = "Framework",
        ["LlamaIndex"] = "Framework", ["XGBoost"] = "Framework",
        ["LightGBM"] = "Framework", ["Tailwind CSS"] = "Framework",
        ["SASS/SCSS"] = "Framework", ["Bootstrap"] = "Framework",

        // Databases
        ["SQL Server"] = "Database", ["PostgreSQL"] = "Database",
        ["MySQL"] = "Database", ["MariaDB"] = "Database",
        ["MongoDB"] = "Database", ["Redis"] = "Database",
        ["Oracle Database"] = "Database", ["Cassandra"] = "Database",
        ["Azure SQL"] = "Database", ["AWS RDS"] = "Database",
        ["Cloud SQL"] = "Database", ["SQLite"] = "Database",
        ["Realm"] = "Database", ["Snowflake"] = "Database",
        ["BigQuery"] = "Database", ["SAP HANA DB"] = "Database",

        // Platforms
        ["AWS"] = "Platform", ["Azure"] = "Platform", ["GCP"] = "Platform",
        ["Firebase"] = "Platform", ["Salesforce Platform"] = "Platform",
        ["Sales Cloud"] = "Platform", ["Service Cloud"] = "Platform",
        ["Marketing Cloud"] = "Platform", ["SAP S/4HANA"] = "Platform",
        ["SAP BTP"] = "Platform", ["SAP ECC"] = "Platform",
        ["SAP Basis"] = "Platform", ["Databricks"] = "Platform",
        ["Delta Lake"] = "Platform", ["AWS SageMaker"] = "Platform",
        ["Azure ML"] = "Platform", ["Vertex AI"] = "Platform",
        ["Linux"] = "Platform", ["Windows Server"] = "Platform",
        ["CentOS"] = "Platform", ["OpenAI API"] = "Platform",
        ["Anthropic API"] = "Platform", ["Active Directory"] = "Platform",
        ["VMware vSphere"] = "Platform", ["Hyper-V"] = "Platform",
        ["Proxmox"] = "Platform",

        // Concepts
        ["REST API"] = "Concept", ["GraphQL"] = "Concept", ["gRPC"] = "Concept",
        ["JWT"] = "Concept", ["OAuth 2.0"] = "Concept",
        ["Agile / Scrum"] = "Concept", ["Scrum"] = "Concept", ["Kanban"] = "Concept",
        ["CI/CD"] = "Concept", ["MLOps"] = "Concept",
        ["RAG (Retrieval Augmented Generation)"] = "Concept",
        ["Prompt Engineering"] = "Concept", ["Fine-tuning"] = "Concept",
        ["RLHF"] = "Concept", ["TCP/IP"] = "Concept",
        ["OWASP Top 10"] = "Concept", ["MITRE ATT&CK"] = "Concept",
        ["SLIs / SLOs / SLAs"] = "Concept", ["Observability"] = "Concept",
        ["Chaos Engineering"] = "Concept", ["Incident Management"] = "Concept",
        ["Post-mortems"] = "Concept", ["Error Budgets"] = "Concept",
        ["Backup & Recovery"] = "Concept", ["High Availability"] = "Concept",
        ["System Design"] = "Concept", ["Architecture Patterns"] = "Concept",
        ["ETL/ELT Pipelines"] = "Concept", ["Data Modeling"] = "Concept",
        ["Data Warehousing"] = "Concept", ["A/B Testing"] = "Concept",
        ["Design Systems"] = "Concept", ["User Research"] = "Concept",
        ["Usability Testing"] = "Concept", ["Accessibility (WCAG 2.1)"] = "Concept",
        ["Responsive Design"] = "Concept", ["Prototyping"] = "Concept",
        ["Wireframing"] = "Concept",

        // Tools (selección — resto cae por default)
        ["Docker"] = "Tool", ["Kubernetes"] = "Tool", ["Terraform"] = "Tool",
        ["Jenkins"] = "Tool", ["GitLab CI/CD"] = "Tool", ["GitHub Actions"] = "Tool",
        ["Ansible"] = "Tool", ["Helm"] = "Tool", ["Git"] = "Tool",
        ["Figma"] = "Tool", ["JIRA"] = "Tool", ["Confluence"] = "Tool",
        ["Postman"] = "Tool", ["Selenium WebDriver"] = "Tool",
        ["Cypress"] = "Tool", ["Playwright"] = "Tool", ["Appium"] = "Tool",
        ["Nmap"] = "Tool", ["Wireshark"] = "Tool", ["Burp Suite"] = "Tool",
        ["Metasploit"] = "Tool", ["Kali Linux"] = "Tool",
        ["Prometheus"] = "Tool", ["Grafana"] = "Tool",
        ["Power BI"] = "Tool", ["Tableau"] = "Tool",
        ["Jupyter Notebooks"] = "Tool", ["Google Colab"] = "Tool",
    };

    // ── Perfiles ───────────────────────────────────────
    public static readonly ProfileInfo[] Profiles =
    {
        // ── Desarrollo de Software ──────────────────
        new("Desarrollo de Software", "Frontend Developer", "\U0001F3A8",
            "Construye interfaces de usuario modernas, responsivas y accesibles para la web.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "HTML5", "CSS3", "JavaScript", "TypeScript", "React", "Angular", "Vue.js" },
            new[] { "Next.js", "Nuxt.js", "Tailwind CSS", "SASS/SCSS", "Bootstrap",
                    "Webpack", "Vite", "ESLint", "Prettier", "Jest", "Cypress",
                    "Testing Library", "Figma", "Responsive Design", "Accessibility (WCAG 2.1)",
                    "PWA", "Web Performance", "SEO técnico" },
            new[] { "Meta Front-End Developer", "AWS Certified Cloud Practitioner" }),

        new("Desarrollo de Software", "Backend Developer", "⚙️",
            "Diseña APIs, lógica de negocio y persistencia de datos en el servidor.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "C#", ".NET / ASP.NET Core", "Java", "Spring Boot", "Python",
                    "Node.js", "SQL Server", "PostgreSQL", "REST API", "Docker" },
            new[] { "Django", "FastAPI", "Flask", "Express.js", "NestJS", "Go", "Rust",
                    "PHP", "Laravel", "MySQL", "MongoDB", "Redis", "RabbitMQ", "Apache Kafka",
                    "GraphQL", "gRPC", "JWT", "OAuth 2.0", "Entity Framework", "Hibernate",
                    "Sequelize", "Unit Testing", "Integration Testing" },
            new[] { "Oracle Certified Java", "Microsoft Azure Developer (AZ-204)", "AWS Developer Associate" }),

        new("Desarrollo de Software", "Full Stack Developer", "\U0001F517",
            "Combina desarrollo frontend y backend para construir aplicaciones end-to-end.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "JavaScript", "TypeScript", "React", "Node.js", "SQL Server",
                    "PostgreSQL", "REST API", "Docker", "Git" },
            new[] { "Python", "C#", "Angular", "Vue.js", "Express.js", ".NET Core",
                    "Django", "MongoDB", "GraphQL", "CI/CD", "AWS", "Azure", "GCP",
                    "HTML5", "CSS3", "Tailwind CSS", "Jest" },
            new[] { "Meta Full-Stack Engineer", "AWS Solutions Architect Associate" }),

        new("Desarrollo de Software", "Mobile Developer", "\U0001F4F1",
            "Construye aplicaciones nativas y multiplataforma para iOS y Android.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Swift", "Kotlin", "React Native", "Flutter" },
            new[] { "SwiftUI", "UIKit", "Jetpack Compose", "Dart", ".NET MAUI",
                    "Xamarin", "Firebase", "SQLite", "Realm", "REST API",
                    "Fastlane", "Bitrise" },
            new[] { "Google Associate Android Developer", "Apple Certified iOS Developer" }),

        // ── Datos e IA ──────────────────────────────
        new("Datos e IA", "Data Engineer", "\U0001F527",
            "Diseña pipelines de datos a escala, ETL/ELT y plataformas de data warehousing.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Python", "SQL", "Apache Spark", "Apache Airflow", "ETL/ELT Pipelines", "AWS" },
            new[] { "Scala", "Java", "Apache Kafka", "Hadoop", "Hive", "Presto", "dbt",
                    "Snowflake", "Delta Lake", "Docker", "Kubernetes",
                    "Data Modeling", "Data Warehousing", "BigQuery", "Databricks" },
            new[] { "AWS Data Engineer Associate", "Azure Data Engineer (DP-203)", "Databricks Certified" }),

        new("Datos e IA", "Data Scientist", "\U0001F4CA",
            "Aplica estadística, ML y experimentación para extraer insights de datos.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Python", "SQL", "Pandas", "NumPy", "Scikit-learn", "Jupyter Notebooks" },
            new[] { "R", "SciPy", "XGBoost", "LightGBM", "TensorFlow", "PyTorch", "Keras",
                    "Google Colab", "A/B Testing", "MLOps" },
            new[] { "Google Data Analytics", "IBM Data Science", "AWS ML Specialty" }),

        new("Datos e IA", "ML / AI Engineer", "\U0001F916",
            "Entrena, despliega y optimiza modelos de ML/IA en producción (incluye RAG y LLMs).",
            new[] { SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Python", "TensorFlow", "PyTorch", "Hugging Face Transformers",
                    "RAG (Retrieval Augmented Generation)", "Docker" },
            new[] { "C++", "LangChain", "LlamaIndex", "OpenAI API", "Anthropic API",
                    "MLOps", "Kubernetes", "AWS SageMaker", "Azure ML", "Vertex AI",
                    "Prompt Engineering", "Fine-tuning", "RLHF" },
            new[] { "AWS ML Specialty", "Google ML Engineer", "DeepLearning.AI Specializations" }),

        new("Datos e IA", "Data Analyst / BI Analyst", "\U0001F4C8",
            "Transforma datos en visualizaciones, reportes y decisiones de negocio.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "SQL", "Power BI", "Tableau" },
            new[] { "Python", "R", "Looker", "Metabase", "Snowflake", "BigQuery",
                    "DAX", "Data Modeling" },
            new[] { "Google Data Analytics", "Microsoft PL-300 (Power BI)", "Tableau Desktop Specialist" }),

        // ── DevOps / Cloud / SRE ────────────────────
        new("DevOps / Cloud / SRE", "DevOps Engineer", "\U0001F501",
            "Automatiza infraestructura, pipelines de entrega y operación de sistemas.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Linux", "Docker", "Kubernetes", "Terraform", "Jenkins",
                    "GitHub Actions", "AWS", "Git" },
            new[] { "Bash", "Python", "Go", "Helm", "Ansible", "GitLab CI/CD",
                    "Azure", "GCP", "Prometheus", "Grafana" },
            new[] { "AWS DevOps Engineer Professional", "Azure DevOps Engineer (AZ-400)",
                    "CKA (Kubernetes)", "HashiCorp Terraform Associate" }),

        new("DevOps / Cloud / SRE", "Cloud Architect", "☁️",
            "Diseña arquitecturas cloud escalables, seguras y bien optimizadas en costo.",
            new[] { SeniorityLevel.Senior },
            new[] { "AWS", "Azure", "GCP", "Terraform", "Kubernetes" },
            new[] { "CI/CD", "System Design", "Architecture Patterns", "High Availability" },
            new[] { "AWS Solutions Architect Professional", "Azure Solutions Architect (AZ-305)",
                    "GCP Professional Cloud Architect" }),

        new("DevOps / Cloud / SRE", "Site Reliability Engineer (SRE)", "\U0001F4E1",
            "Garantiza disponibilidad, performance y observabilidad de sistemas en producción.",
            new[] { SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Linux", "Python", "Kubernetes", "Docker", "Prometheus", "Grafana",
                    "Terraform", "SLIs / SLOs / SLAs", "Observability" },
            new[] { "Go", "Bash", "Ansible", "Error Budgets", "Incident Management",
                    "Post-mortems", "Chaos Engineering" },
            new[] { "CKA", "AWS DevOps Professional", "Google SRE Certification" }),

        // ── Ciberseguridad ──────────────────────────
        new("Ciberseguridad", "Security Analyst / SOC Analyst", "\U0001F6E1️",
            "Monitorea, detecta y responde a incidentes de seguridad en el SOC.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "OWASP Top 10", "MITRE ATT&CK", "Wireshark", "Linux", "Windows Server" },
            new[] { "Nmap", "PowerShell", "Incident Response", "ISO 27001",
                    "NIST Cybersecurity Framework", "Threat Intelligence" },
            new[] { "CompTIA Security+", "CEH", "CISSP", "OSCP" }),

        new("Ciberseguridad", "Penetration Tester / Ethical Hacker", "\U0001F3AF",
            "Ejecuta pruebas de intrusión autorizadas para identificar vulnerabilidades.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Kali Linux", "Burp Suite", "Metasploit", "Nmap", "OWASP Top 10", "Python" },
            new[] { "Parrot OS", "SQLMap", "Bash", "PowerShell",
                    "MITRE ATT&CK", "Social Engineering" },
            new[] { "OSCP", "CEH", "eJPT", "PNPT", "CRTO" }),

        new("Ciberseguridad", "DevSecOps Engineer", "\U0001F510",
            "Integra seguridad en pipelines de CI/CD, contenedores y cloud.",
            new[] { SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Docker", "CI/CD", "OWASP Top 10" },
            new[] { "Kubernetes", "Terraform", "Python", "Bash", "Go", "Cloud Security" },
            new[] { "AWS Security Specialty", "Azure Security Engineer (AZ-500)",
                    "Certified DevSecOps Professional" }),

        // ── Redes e Infraestructura ─────────────────
        new("Redes e Infraestructura", "Network Engineer", "\U0001F310",
            "Diseña, implementa y soporta redes LAN/WAN empresariales.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "TCP/IP", "Wireshark" },
            new[] { "Nmap", "Python", "Ansible" },
            new[] { "CCNA", "CCNP", "JNCIA", "JNCIP", "CompTIA Network+", "Fortinet NSE" }),

        new("Redes e Infraestructura", "SysAdmin / Infra Engineer", "\U0001F5A5️",
            "Administra servidores, directorio activo, virtualización y respaldos.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Linux", "Windows Server", "Active Directory", "VMware vSphere",
                    "Hyper-V", "Bash", "PowerShell" },
            new[] { "CentOS", "Proxmox", "Python", "Ansible", "Backup & Recovery" },
            new[] { "RHCSA", "RHCE", "MCSA Windows Server", "CompTIA Server+",
                    "LPIC-1/2", "ITIL Foundation" }),

        new("Redes e Infraestructura", "Database Administrator (DBA)", "\U0001F5C4️",
            "Opera, tunea y asegura bases de datos críticas en producción.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "SQL Server", "PostgreSQL", "T-SQL", "Backup & Recovery", "High Availability" },
            new[] { "Oracle Database", "MySQL", "MariaDB", "MongoDB", "Redis", "Cassandra",
                    "PL/SQL", "PL/pgSQL", "Azure SQL", "AWS RDS", "Cloud SQL" },
            new[] { "Oracle Certified DBA", "Microsoft DP-300", "AWS Database Specialty",
                    "PostgreSQL Certified" }),

        // ── QA / Testing ────────────────────────────
        new("QA / Testing", "QA Tester (Manual)", "✅",
            "Diseña casos de prueba manuales, valida funcionalidad y gestiona bugs.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "JIRA", "Postman", "SQL", "Agile / Scrum" },
            new[] { "Confluence" },
            new[] { "ISTQB Foundation", "ISTQB Advanced" }),

        new("QA / Testing", "QA Automation Engineer", "\U0001F9EA",
            "Automatiza pruebas funcionales, de regresión y de API.",
            new[] { SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Selenium WebDriver", "Cypress", "Playwright", "Java", "Python",
                    "JavaScript", "CI/CD", "Git" },
            new[] { "Appium", "C#", "Postman", "Docker" },
            new[] { "ISTQB Advanced Test Automation Engineer", "Selenium Certification" }),

        // ── ERP / Consultoría ───────────────────────
        new("ERP / Consultoría", "SAP Consultant", "\U0001F4BC",
            "Implementa y configura módulos SAP para procesos de negocio.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "SAP S/4HANA", "ABAP", "SAP BTP" },
            new[] { "SAP ECC", "SAP Basis", "SAP HANA DB" },
            new[] { "SAP Certified Application Associate", "SAP Certified Technology Associate" }),

        new("ERP / Consultoría", "Salesforce Developer / Admin", "⚡",
            "Desarrolla y administra la plataforma Salesforce (Apex, LWC, flujos).",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Salesforce Platform", "Apex", "SOQL", "Sales Cloud" },
            new[] { "SOSL", "Service Cloud", "Marketing Cloud", "Git" },
            new[] { "Salesforce Administrator", "Salesforce Platform Developer I/II",
                    "Salesforce Architect" }),

        // ── Gestión y Producto ──────────────────────
        new("Gestión y Producto", "Project Manager / Scrum Master", "\U0001F4CB",
            "Planifica y guía entregas iterativas; remueve bloqueos al equipo.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Scrum", "Kanban", "JIRA", "Confluence" },
            new[] { "SAFe" },
            new[] { "PMP", "CSM", "PSM I/II", "SAFe Agilist", "ITIL Foundation" }),

        new("Gestión y Producto", "Tech Lead / Engineering Manager", "\U0001F3DB️",
            "Lidera técnicamente un equipo: diseño, mentoring, roadmap y decisiones.",
            new[] { SeniorityLevel.Senior },
            new[] { "System Design", "Architecture Patterns" },
            new[] { "CI/CD", "Incident Management", "Post-mortems" },
            new[] { "AWS/Azure/GCP Solutions Architect (depende del dominio)" }),

        new("Gestión y Producto", "Product Manager / Product Owner", "\U0001F9ED",
            "Define el producto: descubrimiento, roadmap, prioridades y métricas.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "JIRA" },
            new[] { "Notion", "Confluence", "A/B Testing", "SQL" },
            new[] { "PSPO", "Pragmatic Institute Certified" }),

        // ── UX / UI Design ──────────────────────────
        new("UX / UI Design", "UX/UI Designer", "\U0001F58C️",
            "Investiga usuarios y diseña interfaces usables, accesibles y bellas.",
            new[] { SeniorityLevel.Junior, SeniorityLevel.Mid, SeniorityLevel.Senior },
            new[] { "Figma", "Prototyping", "Wireframing", "Design Systems",
                    "User Research", "Usability Testing" },
            new[] { "Accessibility (WCAG 2.1)", "HTML5", "CSS3", "Tailwind CSS" },
            new[] { "Google UX Design Certificate", "Nielsen Norman Group UX Certification",
                    "Interaction Design Foundation" }),
    };

    public static string CategoryOf(string techName) =>
        TechCategories.TryGetValue(techName, out var cat) ? cat : "Tool";
}
