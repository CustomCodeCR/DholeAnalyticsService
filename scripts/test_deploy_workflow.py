import pathlib
import unittest


class DeployWorkflowTests(unittest.TestCase):
    def test_hosted_build_and_verified_staging_deploy(self):
        workflow = pathlib.Path(".github/workflows/deploy-staging.yml").read_text()
        build = workflow.split("  build:\n", 1)[1].split("  deploy:\n", 1)[0]
        deploy = workflow.split("  deploy:\n", 1)[1]
        self.assertIn("runs-on: ubuntu-latest", build)
        self.assertIn("needs: validate", build)
        self.assertIn("docker build --pull ", build)
        self.assertIn("docker save ", build)
        self.assertIn("sha256sum images.tar.gz > SHA256SUMS", build)
        self.assertIn("actions/upload-artifact@v4", build)
        self.assertIn("needs: build", deploy)
        self.assertIn("runs-on: dhole-staging", deploy)
        self.assertIn("github.event_name != 'pull_request'", deploy)
        self.assertIn("actions/download-artifact@v4", deploy)
        self.assertIn("sha256sum -c SHA256SUMS", deploy)
        self.assertIn('staging-${GITHUB_SHA::12}', deploy)
        self.assertIn("docker image inspect", deploy)
        self.assertNotIn("docker build ", deploy)
        self.assertLess(deploy.index("sha256sum -c SHA256SUMS"), deploy.index("docker load"))
        self.assertLess(deploy.index("Load verified staging images"), deploy.index("Deploy API then Workers"))
        self.assertIn("Ensure isolated Analytics database", deploy)
        self.assertIn("Acquire host deployment lease (shared)", deploy)
