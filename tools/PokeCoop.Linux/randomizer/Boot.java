import java.util.jar.JarFile;

/** Avance la suite des identités de Java, puis lance l'outil : il range alors les types dans le même ordre que sous Windows. */
public class Boot {
    static Object last;

    public static void main(String[] args) throws Exception {
        String jar = System.getProperty("java.class.path").split(java.io.File.pathSeparator)[1];
        String main;
        try (JarFile file = new JarFile(jar)) { main = file.getManifest().getMainAttributes().getValue("Main-Class"); }
        for (int i = Integer.getInteger("crans"); i > 0; i--) System.identityHashCode(last = new Object());
        Class.forName(main).getMethod("main", String[].class).invoke(null, (Object) args);
    }
}
