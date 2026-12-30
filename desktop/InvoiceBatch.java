// SPDX-License-Identifier: AGPL-3.0-or-later
import java.io.*;
import java.util.Base64;
import static java.nio.charset.StandardCharsets.UTF_8;
import org.mustangproject.validator.ZUGFeRDValidator;

// The parent supplies a fresh temporary XML path per request, never a user file name.
public final class InvoiceBatch {
    public static void main(String[] args) throws IOException {
        PrintStream replies = System.out;
        System.setOut(new PrintStream(OutputStream.nullOutputStream()));
        System.setErr(new PrintStream(OutputStream.nullOutputStream()));
        var requests = new BufferedReader(new InputStreamReader(System.in, UTF_8));
        String request;
        while ((request = requests.readLine()) != null) {
            String[] fields = request.split(" ", 2);
            String path = new String(Base64.getDecoder().decode(fields[1]), UTF_8);
            // Match Mustang CLI validate, including notices and arithmetic checks.
            var validator = new ZUGFeRDValidator();
            String xml = validator.validate(path);
            String status = validator.wasCompletelyValid() ? "ok" : "failed";
            replies.println(fields[0] + " " + status + " " + Base64.getEncoder().encodeToString(xml.getBytes(UTF_8)));
            replies.flush();
        }
    }
}
